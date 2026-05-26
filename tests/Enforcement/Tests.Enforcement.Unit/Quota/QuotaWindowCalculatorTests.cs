using Enforcement.Application.Quota;
using Enforcement.Domain.Quota;
using Shouldly;

namespace Tests.Enforcement.Unit.Quota;

public sealed class QuotaWindowCalculatorTests
{
    // ── Key segment format ──

    [Fact]
    public void Calculate_Hourly_KeySegmentContainsHour()
    {
        var now = new DateTime(2026, 5, 26, 14, 37, 22, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Hourly, now);

        window.KeySegment.ShouldBe("2026-05-26T14");
    }

    [Fact]
    public void Calculate_Daily_KeySegmentContainsDay()
    {
        var now = new DateTime(2026, 5, 26, 14, 37, 22, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Daily, now);

        window.KeySegment.ShouldBe("2026-05-26");
    }

    [Fact]
    public void Calculate_Monthly_KeySegmentContainsMonth()
    {
        var now = new DateTime(2026, 5, 26, 14, 37, 22, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Monthly, now);

        window.KeySegment.ShouldBe("2026-05");
    }

    // ── TTL aligns to window boundary ──

    [Fact]
    public void Calculate_Hourly_TtlExpiresAtHourBoundary()
    {
        var now = new DateTime(2026, 5, 26, 14, 37, 22, DateTimeKind.Utc);
        var expectedEnd = new DateTime(2026, 5, 26, 15, 0, 0, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Hourly, now);

        (now + window.Ttl).ShouldBe(expectedEnd);
    }

    [Fact]
    public void Calculate_Daily_TtlExpiresAtDayBoundary()
    {
        var now = new DateTime(2026, 5, 26, 14, 37, 22, DateTimeKind.Utc);
        var expectedEnd = new DateTime(2026, 5, 27, 0, 0, 0, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Daily, now);

        (now + window.Ttl).ShouldBe(expectedEnd);
    }

    [Fact]
    public void Calculate_Monthly_TtlExpiresAtMonthBoundary()
    {
        var now = new DateTime(2026, 5, 26, 14, 37, 22, DateTimeKind.Utc);
        var expectedEnd = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Monthly, now);

        (now + window.Ttl).ShouldBe(expectedEnd);
    }

    // ── Window boundary edge cases ──

    [Fact]
    public void Calculate_Hourly_AtExactHourStart_TtlIsOneHour()
    {
        var now = new DateTime(2026, 5, 26, 14, 0, 0, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Hourly, now);

        window.Ttl.ShouldBe(TimeSpan.FromHours(1));
    }

    [Fact]
    public void Calculate_Monthly_LastDayOfMonth_TtlExpiresAtNextMonthStart()
    {
        var now = new DateTime(2026, 5, 31, 23, 59, 59, DateTimeKind.Utc);
        var expectedEnd = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Monthly, now);

        (now + window.Ttl).ShouldBe(expectedEnd);
    }

    [Fact]
    public void Calculate_Monthly_InFebruaryLeapYear_TtlExpiresAtMarchStart()
    {
        var now = new DateTime(2028, 2, 15, 0, 0, 0, DateTimeKind.Utc);
        var expectedEnd = new DateTime(2028, 3, 1, 0, 0, 0, DateTimeKind.Utc);

        var window = QuotaWindowCalculator.Calculate(QuotaPeriod.Monthly, now);

        (now + window.Ttl).ShouldBe(expectedEnd);
    }
}
