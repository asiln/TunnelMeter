namespace TunnelMeter.Core;

/// <summary>Adds up transfers between frames. Thread-safe.</summary>
public sealed class UsageAggregator(TimeProvider clock)
{
    private const int MaxKeys = 20_000;
    private readonly record struct Key(string App, string? Path, TrafficScope Scope, string Site);
    private readonly Lock _gate = new();
    private Dictionary<Key, (long Down, long Up)> _totals = [];
    private long _since = clock.GetTimestamp();

    public void Add(string app, string? path, TrafficScope scope, string site, long down, long up)
    {
        lock (_gate)
        {
            var key = new Key(app, path, scope, site);
            // While no app is connected this can run for hours: drop site detail rather than grow without limit.
            if (_totals.Count >= MaxKeys && !_totals.ContainsKey(key)) key = key with { Site = "" };
            _totals.TryGetValue(key, out var t);
            _totals[key] = (t.Down + down, t.Up + up);
        }
    }

    public SensorFrame Drain(long lostEvents = 0)
    {
        Dictionary<Key, (long Down, long Up)> totals;
        double seconds;
        lock (_gate)
        {
            (totals, _totals) = (_totals, []);
            var now = clock.GetTimestamp();
            seconds = clock.GetElapsedTime(_since, now).TotalSeconds;
            _since = now;
        }
        return new SensorFrame(clock.GetUtcNow(), seconds, lostEvents,
            [.. totals.Select(t => new SensorEntry(t.Key.App, t.Key.Path, t.Key.Scope, t.Key.Site, t.Value.Down, t.Value.Up))]);
    }
}
