namespace TunnelMeter.Core.Tests;

public class FindingsTests
{
    private const long GB = ByteFormat.GB;
    private static readonly DateOnly Start = new(2026, 12, 1);
    // Two empty days, four full days, then a partial today.
    private static readonly DayUsage[] Days = [.. new long[] { 0, 0, 1, 1, 5, 1, 0 }.Select((v, i) => new DayUsage(Start.AddDays(i), v * GB, 0))];

    [Fact]
    public void Average_skips_days_before_first_use_and_today()
    {
        var f = Findings.Build(Days, [], [], null, null, a => a);
        Assert.Contains(f, x => x.Title.Contains("2.00 GB") && x.Detail.Contains("60.0 GB"));
        Assert.Contains(f, x => x.Title.StartsWith("5 ") && x.Detail.Contains("times the average"));
        Assert.Contains(f, x => x.Title.Contains("not measured yet"));
    }

    [Fact]
    public void Names_top_apps_and_other_devices()
    {
        var f = Findings.Build(Days, [new("idman.exe", 33 * GB, 0)], [new("brave.exe", 3 * GB, 0), new("x.exe", GB, 0)],
            DateTimeOffset.Now, 35 * GB, a => a.Replace(".exe", ""));
        Assert.Contains("35.0 GB", f[0].Title);
        Assert.StartsWith("brave", f[1].Title);
        Assert.Contains("75%", f[1].Detail);
        Assert.Contains(f, x => x.Title.StartsWith("idman used 33.0 GB outside"));
    }

    [Fact] public void Copes_with_no_data() => Assert.Single(Findings.Build([], [], [], null, null, a => a));
}
