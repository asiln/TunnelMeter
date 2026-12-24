using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace TunnelMeter.Core;

/// <summary>Local SQLite database. Thread-safe through one lock: calls are small and infrequent.</summary>
public sealed class UsageStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly Lock _gate = new();

    public UsageStore(string path)
    {
        if (path != ":memory:") Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Run("""
            PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA secure_delete=ON;
            CREATE TABLE IF NOT EXISTS live(hour INTEGER, app TEXT, scope INTEGER, site TEXT, down INTEGER, up INTEGER,
                PRIMARY KEY(hour, app, scope, site)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS history(day INTEGER, profile TEXT, app TEXT, down INTEGER, up INTEGER,
                PRIMARY KEY(day, profile, app)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS app_path(app TEXT PRIMARY KEY, path TEXT) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS setting(key TEXT PRIMARY KEY, value TEXT) WITHOUT ROWID;
            """);
    }

    public void AddLive(SensorFrame frame)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            var hour = frame.Time.ToUnixTimeSeconds() / 3600;
            foreach (var e in frame.Entries)
            {
                Run("""
                    INSERT INTO live VALUES($h,$a,$s,$site,$d,$u)
                    ON CONFLICT DO UPDATE SET down=down+excluded.down, up=up+excluded.up
                    """, ("$h", hour), ("$a", e.App), ("$s", (int)e.Scope), ("$site", e.Site), ("$d", e.Down), ("$u", e.Up));
                if (e.Path is not null)
                    Run("INSERT INTO app_path VALUES($a,$p) ON CONFLICT DO UPDATE SET path=excluded.path", ("$a", e.App), ("$p", e.Path));
            }
            tx.Commit();
        }
    }

    /// <summary>
    /// Stores figures read from Windows. Windows writes recent traffic out late, and until then a repeat query can return
    /// less than before. So today and yesterday only ever go up; older days are settled and replaced outright.
    /// </summary>
    public void SaveHistory(IEnumerable<WindowsUsageHistory.ProfileDay> days, DateOnly today)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var d in days.Where(d => d.Apps.Count > 0))
            {
                if (d.Day < today.AddDays(-1)) Run("DELETE FROM history WHERE day=$d AND profile=$p", ("$d", d.Day.DayNumber), ("$p", d.Profile));
                foreach (var a in d.Apps)
                    Run("INSERT INTO history VALUES($d,$p,$a,$dn,$up) ON CONFLICT DO UPDATE SET down=max(down,excluded.down), up=max(up,excluded.up)", ("$d", d.Day.DayNumber), ("$p", d.Profile), ("$a", a.App), ("$dn", a.Down), ("$up", a.Up));
            }
            tx.Commit();
        }
    }

    /// <summary>Daily totals, one row for every day in the range, including empty days.</summary>
    public IReadOnlyList<DayUsage> Daily(DateOnly from, DateOnly to)
    {
        var totals = new Dictionary<int, (long Vpn, long Direct)>();
        Query("SELECT day, app, SUM(down+up) FROM history WHERE day BETWEEN $f AND $t GROUP BY day, app", r =>
        {
            totals.TryGetValue(r.GetInt32(0), out var t);
            var bytes = r.GetInt64(2);
            totals[r.GetInt32(0)] = VpnCarriers.IsCarrier(r.GetString(1)) ? (t.Vpn + bytes, t.Direct) : (t.Vpn, t.Direct + bytes);
        }, ("$f", from.DayNumber), ("$t", to.DayNumber));
        return [.. Enumerable.Range(from.DayNumber, to.DayNumber - from.DayNumber + 1)
            .Select(n => new DayUsage(DateOnly.FromDayNumber(n), totals.GetValueOrDefault(n).Vpn, totals.GetValueOrDefault(n).Direct))];
    }

    /// <summary>Apps that did not go through the VPN, from Windows history.</summary>
    public IReadOnlyList<AppUsage> DirectApps(DateOnly from, DateOnly to) =>
        Apps("SELECT app, SUM(down), SUM(up) FROM history WHERE day BETWEEN $f AND $t GROUP BY app ORDER BY SUM(down+up) DESC",
            ("$f", from.DayNumber), ("$t", to.DayNumber)).Where(a => !VpnCarriers.IsCarrier(a.App)).ToList();

    /// <summary>Apps measured by the sensor since the given time.</summary>
    public IReadOnlyList<AppUsage> LiveApps(TrafficScope scope, DateTimeOffset since) =>
        Apps("SELECT app, SUM(down), SUM(up) FROM live WHERE scope=$s AND hour>=$h GROUP BY app ORDER BY SUM(down+up) DESC",
            ("$s", (int)scope), ("$h", since.ToUnixTimeSeconds() / 3600));

    /// <summary>Sites one app exchanged data with. <see cref="AppUsage.App"/> holds the site name.</summary>
    public IReadOnlyList<AppUsage> Sites(string app, TrafficScope scope, DateTimeOffset since, int limit = 12) =>
        Apps("SELECT site, SUM(down), SUM(up) FROM live WHERE app=$a AND scope=$s AND hour>=$h AND site<>'' GROUP BY site ORDER BY SUM(down+up) DESC LIMIT $n",
            ("$a", app), ("$s", (int)scope), ("$h", since.ToUnixTimeSeconds() / 3600), ("$n", limit));

    /// <summary>When the sensor first recorded anything, or null if it never ran.</summary>
    public DateTimeOffset? LiveSince()
    {
        DateTimeOffset? first = null;
        Query("SELECT MIN(hour) FROM live", r => { if (!r.IsDBNull(0)) first = DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0) * 3600); });
        return first;
    }

    public void SavePaths(IEnumerable<KeyValuePair<string, string>> paths)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var (app, path) in paths)
                Run("INSERT INTO app_path VALUES($a,$p) ON CONFLICT DO UPDATE SET path=excluded.path", ("$a", app), ("$p", path));
            tx.Commit();
        }
    }

    public string? PathOf(string app)
    {
        string? path = null;
        Query("SELECT path FROM app_path WHERE app=$a", r => path = r.GetString(0), ("$a", app));
        return path;
    }

    /// <summary>Forgets site names older than the cutoff but keeps the totals.</summary>
    public void ForgetSites(DateTimeOffset before)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            var hour = before.ToUnixTimeSeconds() / 3600;
            Run("""
                INSERT INTO live SELECT hour, app, scope, '', SUM(down), SUM(up) FROM live WHERE hour<$h AND site<>'' GROUP BY hour, app, scope
                ON CONFLICT DO UPDATE SET down=down+excluded.down, up=up+excluded.up
                """, ("$h", hour));
            Run("DELETE FROM live WHERE hour<$h AND site<>''", ("$h", hour));
            tx.Commit();
        }
    }

    /// <summary>Deletes everything recorded. Settings stay.</summary>
    public void Clear()
    {
        Run("DELETE FROM live; DELETE FROM history; DELETE FROM app_path;");
        Run("PRAGMA wal_checkpoint(TRUNCATE);");
    }

    public T Load<T>(string key, T fallback)
    {
        string? json = null;
        Query("SELECT value FROM setting WHERE key=$k", r => json = r.GetString(0), ("$k", key));
        try { return json is null ? fallback : JsonSerializer.Deserialize<T>(json) ?? fallback; }
        catch (JsonException) { return fallback; }
    }

    public void Save<T>(string key, T value) =>
        Run("INSERT INTO setting VALUES($k,$v) ON CONFLICT DO UPDATE SET value=excluded.value", ("$k", key), ("$v", JsonSerializer.Serialize(value)));

    private List<AppUsage> Apps(string sql, params (string, object)[] args)
    {
        var list = new List<AppUsage>();
        Query(sql, r => list.Add(new AppUsage(r.GetString(0), r.GetInt64(1), r.GetInt64(2))), args);
        return list;
    }

    private void Run(string sql, params (string Name, object Value)[] args)
    {
        lock (_gate)
        {
            using var cmd = Command(sql, args);
            cmd.ExecuteNonQuery();
        }
    }

    private void Query(string sql, Action<SqliteDataReader> row, params (string Name, object Value)[] args)
    {
        lock (_gate)
        {
            using var cmd = Command(sql, args);
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) row(reader);
        }
    }

    private SqliteCommand Command(string sql, (string Name, object Value)[] args)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }

    public void Dispose() => _db.Dispose();
}
