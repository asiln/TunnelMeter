using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace TunnelMeter.Sensor;

/// <summary>Resolves process ids to app names. svchost.exe is resolved to the Windows service it hosts.</summary>
internal sealed partial class ProcessNames
{
    public sealed record Info(string App, string? Path, bool IsCarrier, long Expires);

    private const int LifetimeMs = 30_000; // process ids are reused, so names must not be cached for long
    private readonly ConcurrentDictionary<int, Info> _cache = new();
    private Dictionary<int, string> _services = [];
    private long _servicesRead = long.MinValue / 2;

    public Info For(int pid)
    {
        var now = Environment.TickCount64;
        if (_cache.TryGetValue(pid, out var known) && known.Expires > now) return known;
        if (_cache.Count > 4096) _cache.Clear();

        var path = pid is 0 or 4 ? null : ImagePath(pid);
        // A process that just exited still deserves its name.
        if (path is null && known is not null) return known;

        string app;
        if (pid is 0 or 4) app = "System";
        else if (path is null) app = "Unidentified";
        else
        {
            app = Path.GetFileName(path).ToLowerInvariant();
            if (app == "svchost.exe") app = $"Service: {ServiceName(pid, now)}";
        }
        var info = new Info(app, app.StartsWith("Service: ", StringComparison.Ordinal) ? null : path, Core.VpnCarriers.IsCarrier(path), now + LifetimeMs);
        _cache[pid] = info;
        return info;
    }

    private string ServiceName(int pid, long now)
    {
        if (now - _servicesRead > 5_000) { _services = ReadServices(); _servicesRead = now; }
        return _services.GetValueOrDefault(pid, "svchost");
    }

    private static string? ImagePath(int pid)
    {
        var handle = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
        if (handle == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }

    private static unsafe Dictionary<int, string> ReadServices()
    {
        var result = new Dictionary<int, List<string>>();
        var manager = OpenSCManager(null, null, 0x0004 /* ENUMERATE_SERVICE */);
        if (manager == 0) return [];
        try
        {
            var resume = 0;
            EnumServicesStatusEx(manager, 0, 0x30, 1, 0, 0, out var needed, out _, ref resume, null);
            if (needed == 0) return [];
            var size = needed + 4096;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                resume = 0;
                if (!EnumServicesStatusEx(manager, 0, 0x30, 1, buffer, size, out _, out var count, ref resume, null)) return [];
                var items = (EnumServiceStatusProcess*)buffer;
                for (var i = 0; i < count; i++)
                {
                    var name = Marshal.PtrToStringUni(items[i].DisplayName) ?? Marshal.PtrToStringUni(items[i].ServiceName) ?? "?";
                    if (!result.TryGetValue(items[i].ProcessId, out var names)) result[items[i].ProcessId] = names = [];
                    names.Add(name);
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { CloseServiceHandle(manager); }
        return result.ToDictionary(p => p.Key, p => string.Join(", ", p.Value.Order().Take(3)));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnumServiceStatusProcess
    {
        public nint ServiceName, DisplayName;
        public int Type, State, Accepted, ExitCode, SpecificExitCode, CheckPoint, WaitHint, ProcessId, Flags;
    }

    [DllImport("kernel32.dll")] private static extern nint OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "OpenSCManagerW")]
    private static extern nint OpenSCManager(string? machine, string? database, int access);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(nint handle);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumServicesStatusExW")]
    private static extern bool EnumServicesStatusEx(nint manager, int level, int type, int state, nint buffer, int size,
        out int needed, out int count, ref int resume, string? group);
}
