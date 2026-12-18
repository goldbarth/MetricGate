using Microsoft.EntityFrameworkCore;
using Shouldly;
using Testcontainers.PostgreSql;
using Usage.Application.Aggregation;
using Usage.Domain.Aggregation;
using Usage.Domain.Events;
using Usage.Infrastructure.Aggregation;
using Usage.Infrastructure.Persistence;

namespace Tests.Usage.Integration.Aggregation;

public sealed class UsageAggregationServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("usage_test")
        .WithUsername("usage")
        .WithPassword("usage_secret")
        .Build();

    private readonly Guid _tenantA = Guid.NewGuid();
    private readonly Guid _tenantB = Guid.NewGuid();
    private readonly DateTimeOffset _hourStart =
        AggregationPeriod.Start(AggregationGranularity.Hourly, DateTimeOffset.UtcNow);

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    // ── Compute ──

    [Fact]
    public async Task AggregatePeriodAsync_ComputesPerTenantCounts()
    {
        await SeedEventsAsync();

        await using var db = CreateDbContext();
        await new UsageAggregationService(db).AggregatePeriodAsync(AggregationGranularity.Hourly, _hourStart);

        var a = await GetAggregateAsync(_tenantA);
        a.ShouldNotBeNull();
        a!.TotalCalls.ShouldBe(5);
        a.AllowedCalls.ShouldBe(3);
        a.DeniedCalls.ShouldBe(2);

        var b = await GetAggregateAsync(_tenantB);
        b.ShouldNotBeNull();
        b!.TotalCalls.ShouldBe(1);
        b.AllowedCalls.ShouldBe(1);
        b.DeniedCalls.ShouldBe(0);
    }

    // ── Idempotent overwrite ──

    [Fact]
    public async Task AggregatePeriodAsync_RerunForCompletedPeriod_IsIdempotent()
    {
        await SeedEventsAsync();

        await using (var db = CreateDbContext())
        {
            var sut = new UsageAggregationService(db);
            await sut.AggregatePeriodAsync(AggregationGranularity.Hourly, _hourStart);
            await sut.AggregatePeriodAsync(AggregationGranularity.Hourly, _hourStart); // re-run
        }

        await using var assertDb = CreateDbContext();
        var rows = await assertDb.UsageAggregates
            .Where(x => x.TenantId == _tenantA
                        && x.Granularity == AggregationGranularity.Hourly
                        && x.Period == _hourStart)
            .ToListAsync();

        rows.Count.ShouldBe(1); // overwritten in place, not duplicated
        rows[0].TotalCalls.ShouldBe(5);
        rows[0].AllowedCalls.ShouldBe(3);
        rows[0].DeniedCalls.ShouldBe(2);
    }

    // ── Helpers ──

    private async Task SeedEventsAsync()
    {
        // Place events inside the aggregated hour. Tenant A: 3 allowed + 2 denied;
        // Tenant B: 1 allowed.
        var inHour = _hourStart.AddMinutes(5);
        await using var db = CreateDbContext();

        db.UsageEvents.AddRange(
            Event(_tenantA, inHour, allowed: true),
            Event(_tenantA, inHour, allowed: true),
            Event(_tenantA, inHour, allowed: true),
            Event(_tenantA, inHour, allowed: false),
            Event(_tenantA, inHour, allowed: false),
            Event(_tenantB, inHour, allowed: true));

        await db.SaveChangesAsync();
    }

    private static UsageEvent Event(Guid tenantId, DateTimeOffset timestamp, bool allowed) =>
        new(
            id: Guid.NewGuid(),
            eventId: Guid.NewGuid(),
            tenantId: tenantId,
            apiKeyId: Guid.NewGuid(),
            timestamp: timestamp,
            allowed: allowed);

    private async Task<UsageAggregate?> GetAggregateAsync(Guid tenantId)
    {
        await using var db = CreateDbContext();
        return await db.UsageAggregates.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId
            && x.Granularity == AggregationGranularity.Hourly
            && x.Period == _hourStart);
    }

    private UsageDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);
}
