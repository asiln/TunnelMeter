namespace TunnelMeter.Core.Tests;

public class StoreAndPlanTests
{
    private const long GB = ByteFormat.GB;
    private static readonly DateOnly Day = new(2026, 12, 20);
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static WindowsUsageHistory.ProfileDay History(DateOnly day, string profile, params (string App, long Bytes)[] apps) =>
        new(day, profile, [.. apps.Select(a => new AppUsage(a.App, a.Bytes, 0))]);

    [Fact]
    public void History_splits_vpn_from_direct_and_fills_gaps()
    {
        using var store = new UsageStore(":memory:");
        store.SaveHistory([History(Day, "home", ("sing-box.exe", 100), ("idman.exe", 40)), History(Day, "phone", ("sing-box.exe", 5))], Day);
        var days = store.Daily(Day.AddDays(-1), Day);
        Assert.Equal([new DayUsage(Day.AddDays(-1), 0, 0), new DayUsage(Day, 105, 40)], days);
        Assert.Equal("idman.exe", Assert.Single(store.DirectApps(Day, Day)).App);
    }

    [Theory]
    [InlineData(0, 80, 105)]  // today: Windows is behind, keep the higher figure
    [InlineData(1, 80, 105)]  // yesterday: may still be settling
    [InlineData(2, 80, 85)]   // older: Windows' settled figure wins
    [InlineData(0, 120, 125)]
    public void Recent_days_never_shrink(int daysAgo, long reread, long expected)
    {
        using var store = new UsageStore(":memory:");
        var today = Day.AddDays(daysAgo);
        store.SaveHistory([History(Day, "home", ("sing-box.exe", 100)), History(Day, "phone", ("sing-box.exe", 5))], today);
        store.SaveHistory([History(Day, "home", ("sing-box.exe", reread)), History(Day, "phone")], today); // empty erases nothing
        Assert.Equal(expected, Assert.Single(store.Daily(Day, Day)).Vpn);
    }

    [Fact]
    public void Live_usage_adds_up_by_scope_and_site()
    {
        using var store = new UsageStore(":memory:");
        var frame = new SensorFrame(Now, 1, 0, [new("brave.exe", @"C:\brave.exe", TrafficScope.Vpn, "a.com", 10, 1),
            new("brave.exe", null, TrafficScope.Vpn, "b.com", 30, 0), new("sing-box.exe", null, TrafficScope.Carrier, "", 50, 0)]);
        store.AddLive(frame);
        store.AddLive(frame);
        Assert.Equal([new AppUsage("brave.exe", 80, 2)], store.LiveApps(TrafficScope.Vpn, Now));
        Assert.Equal("b.com", store.Sites("brave.exe", TrafficScope.Vpn, Now)[0].App);
        Assert.Equal(@"C:\brave.exe", store.PathOf("brave.exe"));

        store.ForgetSites(Now.AddHours(1));
        Assert.Empty(store.Sites("brave.exe", TrafficScope.Vpn, Now));
        Assert.Equal(82, Assert.Single(store.LiveApps(TrafficScope.Vpn, Now)).Total);

        store.Save("plan", new VpnPlan(5));
        store.Clear();
        Assert.Null(store.LiveSince());
        Assert.Equal(5, store.Load("plan", new VpnPlan()).QuotaBytes);
    }

    [Theory]
    [InlineData(1, "2026-12-20", "2026-12-01", "2027-01-01")]
    [InlineData(25, "2026-12-20", "2026-11-25", "2026-12-25")]
    [InlineData(31, "2026-02-10", "2026-01-31", "2026-02-28")]
    [InlineData(31, "2026-03-05", "2026-02-28", "2026-03-31")]
    [InlineData(20, "2026-12-20", "2026-12-20", "2027-01-20")]
    public void Cycles_follow_the_renewal_day(int cycleDay, string today, string start, string end) =>
        Assert.Equal((DateOnly.Parse(start), DateOnly.Parse(end)), new VpnPlan(null, cycleDay).Cycle(DateOnly.Parse(today)));

    [Fact]
    public void Run_out_date_uses_the_average_so_far()
    {
        var plan = new VpnPlan(50 * GB);
        Assert.Equal(new DateOnly(2026, 12, 25), plan.RunsOut(40 * GB, Day)); // 2 GB a day, 10 GB left
        Assert.Null(plan.RunsOut(10 * GB, Day));
        Assert.Equal(Day, plan.RunsOut(60 * GB, Day));
        Assert.Null(new VpnPlan().RunsOut(60 * GB, Day));
    }

    [Fact]
    public void Provider_figure_reveals_other_devices()
    {
        var plan = new VpnPlan(100 * GB, 1, 60 * GB, 25 * GB, Day);
        Assert.Equal(35 * GB, plan.UsedElsewhere(Day));
        Assert.Equal(65 * GB, plan.TotalUsed(30 * GB, Day));
        Assert.Null(plan.UsedElsewhere(new DateOnly(2027, 1, 2))); // new cycle
    }

    [Theory]
    [InlineData(0, "0 B"), InlineData(1536, "1.50 KB"), InlineData(1023L * 1024, "1.00 MB"), InlineData(47L << 30, "47.0 GB")]
    public void Sizes_read_well(long bytes, string expected) => Assert.Equal(expected, ByteFormat.Size(bytes));

    [Theory]
    [InlineData(@"\device\harddiskvolume3\x\IDMan.exe", null, "idman.exe")]
    [InlineData("NearbyShare_21hpf16v5xp10", "", "NearbyShare")]
    [InlineData("", "", "Unidentified")]
    public void Windows_ids_become_names(string id, string? name, string expected) => Assert.Equal(expected, WindowsUsageHistory.AppName(id, name));
}
