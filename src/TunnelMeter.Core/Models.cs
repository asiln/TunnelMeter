namespace TunnelMeter.Core;

public enum TrafficScope
{
    /// <summary>App traffic entering the VPN tunnel. Uses the VPN plan.</summary>
    Vpn = 0,
    /// <summary>App traffic going straight to the internet.</summary>
    Direct = 1,
    /// <summary>Traffic that stays on the local network.</summary>
    Local = 2,
    /// <summary>The VPN client's own encrypted traffic: the plan total, never an app.</summary>
    Carrier = 3,
}

/// <summary>Bytes moved by one app, to one site, since the previous frame.</summary>
public sealed record SensorEntry(string App, string? Path, TrafficScope Scope, string Site, long Down, long Up);

/// <summary>One message from the sensor. <paramref name="Seconds"/> is the time it covers.</summary>
public sealed record SensorFrame(DateTimeOffset Time, double Seconds, long LostEvents, IReadOnlyList<SensorEntry> Entries);

public sealed record AppUsage(string App, long Down, long Up)
{
    public long Total => Down + Up;
}

public sealed record DayUsage(DateOnly Day, long Vpn, long Direct)
{
    public long Total => Vpn + Direct;
}
