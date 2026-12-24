using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using TunnelMeter.Core;

namespace TunnelMeter.Sensor;

/// <summary>
/// Elevated process that turns kernel network events into per-app totals and sends them down a one-way pipe.
/// It accepts no commands, writes no files and opens no ports.
/// Usage: TunnelMeter.Sensor --user SID [--exit-with PID]
/// </summary>
internal static class Program
{
    private const string SessionName = "TunnelMeter-Sensor";
    private static readonly Guid DnsProvider = new("1c95126e-7eea-49a9-a3fe-a378b03ddb4d");
    private static volatile TrafficClassifier _classifier = TrafficClassifier.FromSystem();

    private static Process? _parent; // held so its Exited event stays alive

    private static int Main(string[] args)
    {
        if (Option(args, "--user") is not { } sid) return 2;
        SecurityIdentifier user;
        try { user = new SecurityIdentifier(sid); } catch (ArgumentException) { return 2; }

        NamedPipeServerStream pipe;
        try { pipe = CreatePipe(user); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 3; } // another sensor is running

        using var stop = new CancellationTokenSource();
        if (int.TryParse(Option(args, "--exit-with"), out var parent)) StopWith(parent, stop);

        var usage = new UsageAggregator(TimeProvider.System);
        using var session = new TraceEventSession(SessionName) { BufferSizeMB = 32, StopOnDispose = true };
        // Enabling a provider is what actually starts the session. It must be running before the app connects and asks about it.
        session.EnableProvider(KernelNetworkEvent.Provider, TraceEventLevel.Informational, KernelNetworkEvent.Keywords);
        session.EnableProvider(DnsProvider, TraceEventLevel.Informational);
        var trace = new Thread(() =>
        {
            // If tracing ends for any reason, exit: the app then shows the sensor as stopped instead of showing zeros.
            try { Trace(session, usage); } finally { stop.Cancel(); }
        }) { IsBackground = true, Name = "ETW" };
        trace.Start();

        using (pipe)
        using (new Timer(_ => RefreshAddresses(), null, 3_000, 3_000))
        {
            try { SendAsync(pipe, usage, session, stop.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
        }
        return 0;
    }

    private static void RefreshAddresses()
    {
        try { _classifier = TrafficClassifier.FromSystem(); }
        catch (System.Net.NetworkInformation.NetworkInformationException) { } // adapters mid-change: keep the last list
    }

    private static void Trace(TraceEventSession session, UsageAggregator usage)
    {
        var processes = new ProcessNames();
        var sites = new SiteNames();
        session.Source.AllEvents += e =>
        {
            ReadOnlySpan<byte> data;
            unsafe { data = new ReadOnlySpan<byte>((void*)e.DataStart, e.EventDataLength); }
            if (e.ProviderGuid == KernelNetworkEvent.Provider)
            {
                if (!KernelNetworkEvent.TryParse((int)e.ID, data, out var net) || net.Size == 0) return;
                var process = processes.For(net.Pid);
                if (_classifier.Classify(net.First, net.Second, process.IsCarrier) is not { } where) return;
                usage.Add(process.App, process.Path, where.Scope,
                    where.Scope is TrafficScope.Vpn or TrafficScope.Direct ? sites.For(where.Remote) : "",
                    net.IsSend ? 0 : net.Size, net.IsSend ? net.Size : 0);
            }
            else if (e.ProviderGuid == DnsProvider && (int)e.ID == 3008)
            {
                // QueryName (string), QueryType u32, QueryOptions u64, QueryStatus u32, QueryResults (string)
                var name = ReadString(data, out var length);
                if (data.Length > length + 16) sites.Learn(name, ReadString(data[(length + 16)..], out _));
            }
        };
        session.Source.Process();
    }

    private static string ReadString(ReadOnlySpan<byte> data, out int bytes)
    {
        for (var i = 0; i + 1 < data.Length; i += 2)
            if (data[i] == 0 && data[i + 1] == 0) { bytes = i + 2; return Encoding.Unicode.GetString(data[..i]); }
        bytes = data.Length;
        return "";
    }

    private static async Task SendAsync(NamedPipeServerStream pipe, UsageAggregator usage, TraceEventSession session, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await pipe.WaitForConnectionAsync(stop);
            try
            {
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1 << 16, leaveOpen: true);
                while (true)
                {
                    await writer.WriteLineAsync(PipeProtocol.Write(usage.Drain(LostEvents(session))).AsMemory(), stop);
                    await writer.FlushAsync(stop);
                    await Task.Delay(1000, stop);
                }
            }
            catch (IOException) { } // the app closed; wait for it to come back
            pipe.Disconnect();
        }
    }

    /// <summary>A diagnostic figure only: failing to read it must never stop measuring.</summary>
    private static long LostEvents(TraceEventSession session)
    {
        try { return session.EventsLost; }
        catch (System.Runtime.InteropServices.COMException) { return 0; }
    }

    private static NamedPipeServerStream CreatePipe(SecurityIdentifier user)
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PipeProtocol.PipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 1 << 16, security);
    }

    private static void StopWith(int pid, CancellationTokenSource stop)
    {
        try
        {
            _parent = Process.GetProcessById(pid);
            _parent.EnableRaisingEvents = true;
            _parent.Exited += (_, _) => stop.Cancel();
            if (_parent.HasExited) stop.Cancel();
        }
        catch (ArgumentException) { stop.Cancel(); }
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
