namespace TunnelMeter.Core;

public sealed record Finding(string Title, string Detail);

/// <summary>Turns the numbers into plain sentences, most useful first.</summary>
public static class Findings
{
    /// <param name="vpnApps">Apps measured inside the VPN. Empty when the sensor has not run.</param>
    /// <param name="label">Gives an app's display name.</param>
    public static IReadOnlyList<Finding> Build(IReadOnlyList<DayUsage> days, IReadOnlyList<AppUsage> directApps,
        IReadOnlyList<AppUsage> vpnApps, DateTimeOffset? measuredSince, long? usedElsewhere, Func<string, string> label)
    {
        var list = new List<Finding>();
        var vpnTotal = days.Sum(d => d.Vpn);

        if (usedElsewhere > ByteFormat.GB)
            list.Add(new($"{ByteFormat.Size(usedElsewhere.Value)} of the plan was not used by this PC",
                "Your provider counted more than this PC sent. Another device is probably on the same plan."));

        var measured = vpnApps.Sum(a => a.Total);
        if (measured > 0 && measuredSince is { } since)
            list.Add(new($"{label(vpnApps[0].App)} uses the most VPN data",
                $"{ByteFormat.Size(vpnApps[0].Total)}, {vpnApps[0].Total * 100 / measured}% of app traffic through the VPN since {since.LocalDateTime:d MMM}."));
        else
            list.Add(new("Apps inside the VPN are not measured yet",
                "Windows only records the VPN as a whole. Turn on per-app measuring to see which apps are behind it."));

        // Days before the first recorded use would drag the average down, and today is not over yet.
        var full = days.SkipWhile(d => d.Total == 0).SkipLast(1).ToList();
        if (vpnTotal > 0 && full.Count >= 3)
        {
            var average = full.Average(d => (double)d.Vpn);
            list.Add(new($"The VPN uses {ByteFormat.Size(average)} on an average day", $"At that pace, 30 days uses {ByteFormat.Size(average * 30)}."));
            var peak = full.MaxBy(d => d.Vpn)!;
            if (peak.Vpn > average * 1.8)
                list.Add(new($"{peak.Day:d MMMM} was the heaviest VPN day", $"{ByteFormat.Size(peak.Vpn)}, {peak.Vpn / average:0.0} times the average."));
        }

        if (directApps.Count > 0 && directApps[0].Total > ByteFormat.GB)
            list.Add(new($"{label(directApps[0].App)} used {ByteFormat.Size(directApps[0].Total)} outside the VPN",
                "This does not count against your VPN plan, only your internet connection."));
        return list;
    }
}
