using Shouldly;
using Usage.Application.Aggregation;
using Usage.Domain.Aggregation;

namespace Tests.Usage.Unit.Aggregation;

public sealed class AggregationPeriodTests
{
    // ── Start: align to grain ──

    [Fact]
    public void Start_Hourly_TruncatesToHour()
    {
        var instant = new DateTimeOffset(2026, 6, 15, 10, 37, 42, TimeSpan.Zero);

        AggregationPeriod.Start(AggregationGranularity.Hourly, instant)
            .ShouldBe(new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Start_Daily_TruncatesToMidnightUtc()
    {
        var instant = new DateTimeOffset(2026, 6, 15, 10, 37, 42, TimeSpan.Zero);

        AggregationPeriod.Start(AggregationGranularity.Daily, instant)
            .ShouldBe(new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Start_Monthly_TruncatesToFirstOfMonth()
    {
        var instant = new DateTimeOffset(2026, 6, 15, 10, 37, 42, TimeSpan.Zero);

        AggregationPeriod.Start(AggregationGranularity.Monthly, instant)
            .ShouldBe(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Start_ConvertsToUtcBeforeAligning()
    {
        // 10:30 at +02:00 == 08:30 UTC, so the hour bucket is 08:00 UTC.
        var instant = new DateTimeOffset(2026, 6, 15, 10, 30, 0, TimeSpan.FromHours(2));

        AggregationPeriod.Start(AggregationGranularity.Hourly, instant)
            .ShouldBe(new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero));
    }

    // ── Next: exclusive period end ──

    [Fact]
    public void Next_Hourly_AddsOneHour()
    {
        var start = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        AggregationPeriod.Next(AggregationGranularity.Hourly, start)
            .ShouldBe(new DateTimeOffset(2026, 6, 15, 11, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Next_Monthly_HandlesVaryingMonthLength()
    {
        var february = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

        AggregationPeriod.Next(AggregationGranularity.Monthly, february)
            .ShouldBe(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
    }

    // ── RecentCompleted ──

    [Fact]
    public void RecentCompleted_Hourly_ExcludesCurrentPeriod_OldestFirst()
    {
        var now = new DateTimeOffset(2026, 6, 15, 10, 30, 0, TimeSpan.Zero);

        var periods = AggregationPeriod.RecentCompleted(AggregationGranularity.Hourly, now, 2);

        periods.ShouldBe(new[]
        {
            new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.Zero),
        });
    }

    [Fact]
    public void RecentCompleted_Daily_CrossesMonthBoundary()
    {
        var now = new DateTimeOffset(2026, 3, 2, 0, 30, 0, TimeSpan.Zero);

        var periods = AggregationPeriod.RecentCompleted(AggregationGranularity.Daily, now, 3);

        periods.ShouldBe(new[]
        {
            new DateTimeOffset(2026, 2, 27, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 2, 28, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
        });
    }

    [Fact]
    public void RecentCompleted_Monthly_ReturnsPreviousMonths()
    {
        var now = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        var periods = AggregationPeriod.RecentCompleted(AggregationGranularity.Monthly, now, 2);

        periods.ShouldBe(new[]
        {
            new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero),
        });
    }

    [Fact]
    public void RecentCompleted_ZeroCount_IsEmpty()
    {
        var now = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        AggregationPeriod.RecentCompleted(AggregationGranularity.Hourly, now, 0).ShouldBeEmpty();
    }
}
