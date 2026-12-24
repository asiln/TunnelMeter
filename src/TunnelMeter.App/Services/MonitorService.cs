using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net.NetworkInformation;
using System.Security.Principal;
using System.Text;
using System.Windows.Threading;
using TunnelMeter.Core;

namespace TunnelMeter.App.Services;

public enum SensorState { Off, Starting, Running }

public sealed record LiveApp(string App, TrafficScope Scope, double Down, double Up)
{
    public double Total => Down + Up;
}

/// <summary>Owns all data sources. Members are read on the UI thread; <see cref="Updated"/> is raised there once a second.</summary>
public sealed class MonitorService : IDisposable
{
    public const int HistoryDays = 30;
    /// <summary>Set only when a full read finished, so an interrupted first run is not mistaken for complete history.</summary>
    private const string CompleteKey = "history-complete";
    private const double Smoothing = 0.5;

    private readonly Dispatcher _ui;
    private readonly CancellationTokenSource _stop = new();
    private readonly WindowsUsageHistory _history = new();
    private readonly UsageAggregator _unsaved = new(TimeProvider.System);
    private readonly Dictionary<(string App, TrafficScope Scope), LiveApp> _live = [];
    private readonly DispatcherTimer _tick;
    private (long Down, long Up, long At)? _lastCounters;
    private int _ticks;

    public UsageStore Store { get; }
    public event Action? Updated;
    /// <summary>Raised when stored totals changed.</summary>
    public event Action? HistoryChanged;

    public SensorState Sensor { get; private set; }
    public string? SensorMessage { get; private set; }
    public bool HistoryLoading { get; private set; } = true;
    public string? HistoryError { get; private set; }
    public DayUsage Today { get; private set; } = new(DateOnly.FromDateTime(DateTime.Now), 0, 0);
    public long CycleVpn { get; private set; }
    public VpnPlan Plan { get; private set; }
    /// <summary>Total internet speed from the physical adapters, in bytes per second.</summary>
    public double Down { get; private set; }
    public double Up { get; private set; }
    public Queue<double> RecentRates { get; } = new(Enumerable.Repeat(0d, 60));
    public IReadOnlyList<LiveApp> LiveApps { get; private set; } = [];

    public MonitorService(UsageStore store, Dispatcher ui)
    {
        Store = store;
        _ui = ui;
        Plan = store.Load("plan", new VpnPlan());
        _tick = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick(), ui);
        _tick.Stop();
    }

    public void Start()
    {
        RecalculateTotals();
        Store.ForgetSites(DateTimeOffset.Now.AddDays(-HistoryDays));
        _tick.Start();
        _ = Task.Run(HistoryLoopAsync);
        _ = Task.Run(SensorLoopAsync);
    }

    public void SavePlan(VpnPlan plan)
    {
        Plan = plan;
        Store.Save("plan", plan);
        RecalculateTotals();
        HistoryChanged?.Invoke();
    }

    public void DeleteData()
    {
        _unsaved.Drain();
        Store.Clear();
        Store.Save<DateOnly?>(CompleteKey, null);
        RecalculateTotals();
        HistoryLoading = true;
        HistoryChanged?.Invoke();
        var today = DateOnly.FromDateTime(DateTime.Now);
        _ = Task.Run(() => ReadHistoryAsync(today.AddDays(1 - HistoryDays), today, connectedOnly: false));
    }

    /// <summary>Starts the elevated sensor. Windows asks the user for approval.</summary>
    public void StartSensor()
    {
        if (Sensor != SensorState.Off) return;
        SensorMessage = null;
        if (FindSensor() is not { } path) { SensorMessage = "The sensor program is missing. Reinstall TunnelMeter."; Updated?.Invoke(); return; }
        Sensor = SensorState.Starting;
        Updated?.Invoke();
        var sid = WindowsIdentity.GetCurrent().User!.Value;
        Task.Run(async () =>
        {
            string? problem = null;
            try
            {
                using var process = Process.Start(new ProcessStartInfo(path, $"--user {sid} --exit-with {Environment.ProcessId}") { UseShellExecute = true, Verb = "runas" });
                for (var i = 0; i < 40 && Sensor == SensorState.Starting; i++)
                {
                    await Task.Delay(250);
                    if (process?.HasExited == true && Sensor == SensorState.Starting)
                    {
                        problem = $"The sensor stopped unexpectedly (code 0x{process.ExitCode:X}). Details are in Windows Event Viewer, under Application.";
                        break;
                    }
                }
                if (Sensor == SensorState.Starting) problem ??= "The sensor started but did not respond.";
            }
            catch (Win32Exception e) { problem = e.NativeErrorCode == 1223 ? "Approval was declined, so per-app measuring stays off." : e.Message; }
            if (problem is not null) await _ui.InvokeAsync(() =>
            {
                if (Sensor == SensorState.Running) return;
                (Sensor, SensorMessage) = (SensorState.Off, problem);
                Updated?.Invoke();
            });
        });
    }

    private static string? FindSensor()
    {
        const string exe = "TunnelMeter.Sensor.exe";
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "sensor", exe),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\TunnelMeter.Sensor", Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), exe)),
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    private void Tick()
    {
        ReadCounters();
        if (++_ticks % 15 == 0) Flush();
        if (Today.Day != DateOnly.FromDateTime(DateTime.Now)) RecalculateTotals();
        Updated?.Invoke();
    }

    private void Flush()
    {
        var frame = _unsaved.Drain();
        if (frame.Entries.Count == 0) return;
        Store.AddLive(frame);
        RecalculateTotals();
    }

    private void ReadCounters()
    {
        long down = 0, up = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            // Windows lists filter layers of the same card as separate adapters with the same counters.
            if (nic.GetPhysicalAddress().GetAddressBytes().Length == 0 || nic.Name.Contains("-0000", StringComparison.Ordinal)) continue;
            if (TrafficClassifier.KindOf(nic.Name, nic.Description, nic.NetworkInterfaceType) != AdapterKind.Physical) continue;
            var s = nic.GetIPStatistics();
            down += s.BytesReceived;
            up += s.BytesSent;
        }
        var now = Stopwatch.GetTimestamp();
        if (_lastCounters is { } last && down >= last.Down && up >= last.Up)
        {
            var seconds = Stopwatch.GetElapsedTime(last.At, now).TotalSeconds;
            if (seconds > 0)
            {
                Down = Down * (1 - Smoothing) + (down - last.Down) / seconds * Smoothing;
                Up = Up * (1 - Smoothing) + (up - last.Up) / seconds * Smoothing;
            }
        }
        _lastCounters = (down, up, now);
        RecentRates.Dequeue();
        RecentRates.Enqueue(Down + Up);
    }

    private async Task HistoryLoopAsync()
    {
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var from = today.AddDays(1 - HistoryDays);
            // Days settle within two days, so re-read only from just before the last complete read.
            if (Store.Load<DateOnly?>(CompleteKey, null) is { } last && last.AddDays(-2) > from) from = last.AddDays(-2);
            if (from > today) from = today;
            await ReadHistoryAsync(from, today, connectedOnly: false);
            while (true)
            {
                await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token);
                var now = DateOnly.FromDateTime(DateTime.Now);
                await ReadHistoryAsync(today, now, connectedOnly: true); // also finishes yesterday after midnight
                today = now;
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task ReadHistoryAsync(DateOnly from, DateOnly to, bool connectedOnly)
    {
        string? error = null;
        try
        {
            await foreach (var day in _history.ReadAsync(from, to, connectedOnly, _stop.Token))
            {
                Store.SaveHistory([day], DateOnly.FromDateTime(DateTime.Now));
                Store.SavePaths(_history.Paths);
                await _ui.InvokeAsync(ShowNewTotals);
            }
            if (!connectedOnly) Store.Save<DateOnly?>(CompleteKey, to);
        }
        catch (Exception e) when (e is not OperationCanceledException) { error = e.Message; }
        await _ui.InvokeAsync(() =>
        {
            HistoryLoading = false;
            HistoryError = error;
            ShowNewTotals();
        });
    }

    private void ShowNewTotals()
    {
        RecalculateTotals();
        HistoryChanged?.Invoke();
    }

    private void RecalculateTotals()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = Store.Daily(Plan.Cycle(today).Start, today);
        // Windows history runs late; the sensor's own count is exact for as long as it has been running.
        var midnight = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue));
        long Measured(TrafficScope scope) => Store.LiveApps(scope, midnight).Sum(a => a.Total);
        Today = days[^1] with
        {
            Vpn = Math.Max(days[^1].Vpn, Measured(TrafficScope.Carrier)),
            Direct = Math.Max(days[^1].Direct, Measured(TrafficScope.Direct)),
        };
        CycleVpn = days.SkipLast(1).Sum(d => d.Vpn) + Today.Vpn;
    }

    private async Task SensorLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeClientStream(".", PipeProtocol.PipeName, PipeDirection.In, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(500, _stop.Token);
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                while (await reader.ReadLineAsync(_stop.Token) is { } line)
                    if (PipeProtocol.Read(line) is { } frame) await _ui.InvokeAsync(() => OnFrame(frame));
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
            await _ui.InvokeAsync(() =>
            {
                if (Sensor == SensorState.Running) (Sensor, SensorMessage) = (SensorState.Off, "The sensor stopped.");
                if (Sensor == SensorState.Off) { _live.Clear(); LiveApps = []; }
            });
            try { await Task.Delay(1000, _stop.Token); } catch (OperationCanceledException) { return; }
        }
    }

    private void OnFrame(SensorFrame frame)
    {
        (Sensor, SensorMessage) = (SensorState.Running, frame.LostEvents > 0 ? $"{frame.LostEvents:N0} events were missed under heavy load." : null);
        foreach (var e in frame.Entries) _unsaved.Add(e.App, e.Path, e.Scope, e.Site, e.Down, e.Up);

        var seconds = Math.Max(frame.Seconds, 0.5);
        var current = frame.Entries.Where(e => e.Scope is TrafficScope.Vpn or TrafficScope.Direct)
            .GroupBy(e => (e.App, e.Scope)).ToDictionary(g => g.Key, g => (Down: g.Sum(e => e.Down) / seconds, Up: g.Sum(e => e.Up) / seconds));
        foreach (var key in current.Keys.Union(_live.Keys).ToList())
        {
            var now = current.GetValueOrDefault(key);
            var old = _live.GetValueOrDefault(key);
            var next = new LiveApp(key.App, key.Scope, (old?.Down ?? now.Down) * (1 - Smoothing) + now.Down * Smoothing, (old?.Up ?? now.Up) * (1 - Smoothing) + now.Up * Smoothing);
            if (next.Total < 20) _live.Remove(key); else _live[key] = next;
        }
        LiveApps = [.. _live.Values.OrderByDescending(a => a.Total)];
    }

    public void Dispose()
    {
        _tick.Stop();
        _stop.Cancel();
        Flush();
        Store.Dispose();
    }
}
