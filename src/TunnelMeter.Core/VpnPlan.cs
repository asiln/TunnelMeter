namespace TunnelMeter.Core;

/// <param name="QuotaBytes">Plan size, or null when not set.</param>
/// <param name="CycleDay">Day of the month the plan renews.</param>
/// <param name="ProviderBytes">Usage the VPN provider reported, if entered.</param>
/// <param name="MeasuredAtEntry">What this PC had used at that moment, so the two stay comparable.</param>
/// <param name="EnteredOn">When the provider figure was entered.</param>
public sealed record VpnPlan(long? QuotaBytes = null, int CycleDay = 1, long? ProviderBytes = null, long MeasuredAtEntry = 0, DateOnly? EnteredOn = null)
{
    public (DateOnly Start, DateOnly End) Cycle(DateOnly today)
    {
        var start = On(today.Year, today.Month);
        if (start > today)
        {
            var previous = today.AddMonths(-1);
            start = On(previous.Year, previous.Month);
        }
        var next = start.AddMonths(1);
        return (start, On(next.Year, next.Month));
    }

    // A plan renewing on the 31st renews on the last day of shorter months.
    private DateOnly On(int year, int month) => new(year, month, Math.Min(Math.Clamp(CycleDay, 1, 31), DateTime.DaysInMonth(year, month)));

    /// <summary>Usage the provider counted that this PC did not cause. Null when unknown or from an earlier cycle.</summary>
    public long? UsedElsewhere(DateOnly today) =>
        ProviderBytes is { } reported && EnteredOn is { } on && on >= Cycle(today).Start
            ? Math.Max(0, reported - MeasuredAtEntry) : null;

    /// <summary>Everything known to count against the plan this cycle.</summary>
    public long TotalUsed(long measured, DateOnly today) => measured + (UsedElsewhere(today) ?? 0);

    /// <summary>The day the plan runs out at the average rate so far, or null if it lasts the cycle.</summary>
    public DateOnly? RunsOut(long measured, DateOnly today)
    {
        if (QuotaBytes is not { } quota) return null;
        var used = TotalUsed(measured, today);
        if (used >= quota) return today;
        var (start, end) = Cycle(today);
        var perDay = used / (double)(today.DayNumber - start.DayNumber + 1);
        if (perDay <= 0) return null;
        var daysLeft = (quota - used) / perDay;
        if (daysLeft >= end.DayNumber - today.DayNumber) return null;
        return today.AddDays((int)daysLeft);
    }
}
