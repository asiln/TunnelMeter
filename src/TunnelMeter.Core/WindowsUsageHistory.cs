using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Networking.Connectivity;

namespace TunnelMeter.Core;

/// <summary>
/// Per-app usage Windows already records (Settings, Data usage). Needs no admin rights,
/// but sees all VPN traffic as the VPN client.
/// </summary>
public sealed class WindowsUsageHistory
{
    private static readonly NetworkUsageStates AnyState = new() { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare };

    public sealed record ProfileDay(DateOnly Day, string Profile, IReadOnlyList<AppUsage> Apps);

    /// <summary>Where each app seen so far is installed, for its icon and full name.</summary>
    public ConcurrentDictionary<string, string> Paths { get; } = new();

    /// <summary>
    /// Yields one network's day at a time. Windows answers these queries one by one at up to a second each, and a PC can
    /// have dozens of saved networks, so results come most useful first: networks in use, then newest days.
    /// </summary>
    /// <param name="connectedOnly">Skip saved networks that are not in use now, for refreshing today.</param>
    public async IAsyncEnumerable<ProfileDay> ReadAsync(DateOnly from, DateOnly to, bool connectedOnly, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var profiles = NetworkInformation.GetConnectionProfiles()
            .Select(p => (Profile: p, Connected: p.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None))
            .Where(p => !connectedOnly || p.Connected)
            .OrderByDescending(p => p.Connected) // stable: Windows already lists preferred networks first
            .Select(p => p.Profile).ToList();

        foreach (var profile in profiles)
        {
            // Most saved networks have no recent traffic: one wide query rules them out.
            if (from != to && !connectedOnly && (await QueryAsync(profile, from, to, ct)).Count == 0) continue;
            for (var day = to; day >= from; day = day.AddDays(-1))
            {
                var apps = await QueryAsync(profile, day, day, ct);
                if (apps.Count > 0) yield return new ProfileDay(day, profile.ProfileName, apps);
            }
        }
    }

    private async Task<IReadOnlyList<AppUsage>> QueryAsync(ConnectionProfile profile, DateOnly start, DateOnly endInclusive, CancellationToken ct)
    {
        var begin = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue));
        var end = new DateTimeOffset(endInclusive.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (end > DateTimeOffset.Now) end = DateTimeOffset.Now;
        try
        {
            var usage = await profile.GetAttributedNetworkUsageAsync(begin, end, AnyState).AsTask(ct);
            foreach (var u in usage)
                if (DosPath(u.AttributionId) is { } path) Paths[AppName(u.AttributionId, null)] = path;
            return [.. usage.GroupBy(u => AppName(u.AttributionId, u.AttributionName))
                .Select(g => new AppUsage(g.Key, g.Sum(u => (long)u.BytesReceived), g.Sum(u => (long)u.BytesSent)))
                .Where(u => u.Total > 0)];
        }
        catch (Exception e) when (e is not OperationCanceledException) { return []; } // some profiles refuse the query
    }

    /// <summary>Turns an attribution id (device path or package family) into a short app name.</summary>
    public static string AppName(string? id, string? name)
    {
        if (string.IsNullOrWhiteSpace(id)) return string.IsNullOrWhiteSpace(name) ? "Unidentified" : name;
        if (id.Contains('\\')) return id[(id.LastIndexOf('\\') + 1)..].ToLowerInvariant();
        var underscore = id.IndexOf('_');
        return underscore > 0 ? id[..underscore] : id;
    }

    /// <summary>\device\harddiskvolume3\x.exe to C:\x.exe.</summary>
    private static string? DosPath(string? id)
    {
        if (id is null || !id.StartsWith(@"\device\", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var (device, drive) in Drives.Value)
            if (id.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase)) return drive + id[device.Length..];
        return null;
    }

    private static readonly Lazy<Dictionary<string, string>> Drives = new(() =>
    {
        var map = new Dictionary<string, string>();
        foreach (var drive in Environment.GetLogicalDrives().Select(d => d.TrimEnd('\\')))
        {
            var target = new StringBuilder(512);
            if (QueryDosDevice(drive, target, target.Capacity) > 0) map[target.ToString()] = drive;
        }
        return map;
    });

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryDosDeviceW")]
    private static extern int QueryDosDevice(string name, StringBuilder target, int size);
}
