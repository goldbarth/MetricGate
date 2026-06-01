using Usage.Domain.Aggregation;

namespace Usage.Application.Aggregation;

/// <summary>
/// Pure UTC period arithmetic for the aggregation worker. All returned instants
/// are aligned to the start of their grain in UTC.
/// </summary>
public static class AggregationPeriod
{
    /// <summary>Start of the period containing <paramref name="instant"/>, in UTC.</summary>
    public static DateTimeOffset Start(AggregationGranularity granularity, DateTimeOffset instant)
    {
        var u = instant.ToUniversalTime();
        return granularity switch
        {
            AggregationGranularity.Hourly => new DateTimeOffset(u.Year, u.Month, u.Day, u.Hour, 0, 0, TimeSpan.Zero),
            AggregationGranularity.Daily => new DateTimeOffset(u.Year, u.Month, u.Day, 0, 0, 0, TimeSpan.Zero),
            AggregationGranularity.Monthly => new DateTimeOffset(u.Year, u.Month, 1, 0, 0, 0, TimeSpan.Zero),
            _ => throw new ArgumentOutOfRangeException(nameof(granularity), granularity, null),
        };
    }

    /// <summary>Start of the period immediately after <paramref name="periodStart"/> (its exclusive end).</summary>
    public static DateTimeOffset Next(AggregationGranularity granularity, DateTimeOffset periodStart) =>
        granularity switch
        {
            AggregationGranularity.Hourly => periodStart.AddHours(1),
            AggregationGranularity.Daily => periodStart.AddDays(1),
            AggregationGranularity.Monthly => periodStart.AddMonths(1),
            _ => throw new ArgumentOutOfRangeException(nameof(granularity), granularity, null),
        };

    /// <summary>
    /// The <paramref name="count"/> most recently *completed* period starts (the
    /// in-progress period containing <paramref name="now"/> is excluded), ordered
    /// oldest first.
    /// </summary>
    public static IReadOnlyList<DateTimeOffset> RecentCompleted(
        AggregationGranularity granularity, DateTimeOffset now, int count)
    {
        var current = Start(granularity, now);
        var periods = new List<DateTimeOffset>(Math.Max(0, count));

        var period = current;
        for (var i = 0; i < count; i++)
        {
            period = StepBack(granularity, period);
            periods.Add(period);
        }

        periods.Reverse();
        return periods;
    }

    private static DateTimeOffset StepBack(AggregationGranularity granularity, DateTimeOffset periodStart) =>
        granularity switch
        {
            AggregationGranularity.Hourly => periodStart.AddHours(-1),
            AggregationGranularity.Daily => periodStart.AddDays(-1),
            AggregationGranularity.Monthly => periodStart.AddMonths(-1),
            _ => throw new ArgumentOutOfRangeException(nameof(granularity), granularity, null),
        };
}
