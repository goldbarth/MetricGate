using Enforcement.Domain.Quota;

namespace Enforcement.Application.Quota;

public static class QuotaWindowCalculator
{
    public static QuotaWindow Calculate(QuotaPeriod period, DateTime utcNow)
    {
        return period switch
        {
            QuotaPeriod.Hourly => Hourly(utcNow),
            QuotaPeriod.Daily => Daily(utcNow),
            QuotaPeriod.Monthly => Monthly(utcNow),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, null)
        };
    }

    private static QuotaWindow Hourly(DateTime utcNow)
    {
        var windowStart = new DateTime(utcNow.Year, utcNow.Month, utcNow.Day, utcNow.Hour, 0, 0, DateTimeKind.Utc);
        var windowEnd = windowStart.AddHours(1);
        return new QuotaWindow(
            KeySegment: windowStart.ToString("yyyy-MM-ddTHH"),
            Ttl: windowEnd - utcNow);
    }

    private static QuotaWindow Daily(DateTime utcNow)
    {
        var windowStart = new DateTime(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, DateTimeKind.Utc);
        var windowEnd = windowStart.AddDays(1);
        return new QuotaWindow(
            KeySegment: windowStart.ToString("yyyy-MM-dd"),
            Ttl: windowEnd - utcNow);
    }

    private static QuotaWindow Monthly(DateTime utcNow)
    {
        var windowStart = new DateTime(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var windowEnd = windowStart.AddMonths(1);
        return new QuotaWindow(
            KeySegment: windowStart.ToString("yyyy-MM"),
            Ttl: windowEnd - utcNow);
    }
}
