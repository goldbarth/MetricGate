using Microsoft.EntityFrameworkCore;
using Shouldly;
using Testcontainers.PostgreSql;
using Usage.Domain.Aggregation;
using Usage.Domain.Hierarchy;
using Usage.Infrastructure.Hierarchy;
using Usage.Infrastructure.Persistence;
using Usage.Infrastructure.Reports;

namespace Tests.Usage.Integration.Reports;

public sealed class UsageReportQueryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("usage_test")
        .WithUsername("usage")
        .WithPassword("usage_secret")
        .Build();

    private readonly Guid _root = Guid.NewGuid();
    private readonly Guid _child = Guid.NewGuid();
    private readonly Guid _unrelated = Guid.NewGuid();

    private readonly DateTimeOffset _p1 = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly DateTimeOffset _p2 = new(2026, 6, 1, 11, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
        await SeedAsync(db);
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    // ── Subtree rollup ──

    [Fact]
    public async Task GetSubtreeReportAsync_SumsAcrossSubtree_ExcludingUnrelatedTenants()
    {
        await using var db = CreateDbContext();
        var report = await Query(db).GetSubtreeReportAsync(_root, AggregationGranularity.Hourly, null, null, null, 100);

        report.Items.Count.ShouldBe(2);

        // p1: root(10/8/2) + child(5/5/0) = 15/13/2 — the unrelated tenant (100) is excluded.
        report.Items[0].Period.ShouldBe(_p1);
        report.Items[0].TotalCalls.ShouldBe(15);
        report.Items[0].AllowedCalls.ShouldBe(13);
        report.Items[0].DeniedCalls.ShouldBe(2);

        // p2: root(3/3/0) + child(7/6/1) = 10/9/1
        report.Items[1].Period.ShouldBe(_p2);
        report.Items[1].TotalCalls.ShouldBe(10);
        report.Items[1].AllowedCalls.ShouldBe(9);
        report.Items[1].DeniedCalls.ShouldBe(1);

        report.NextCursor.ShouldBeNull();
    }

    [Fact]
    public async Task GetSubtreeReportAsync_LeafTenant_ReturnsOnlyItsOwnData()
    {
        await using var db = CreateDbContext();
        var report = await Query(db).GetSubtreeReportAsync(_child, AggregationGranularity.Hourly, null, null, null, 100);

        report.Items[0].TotalCalls.ShouldBe(5); // child only, not the parent's
    }

    // ── Keyset pagination ──

    [Fact]
    public async Task GetSubtreeReportAsync_PagesByCursor()
    {
        await using var db = CreateDbContext();
        var query = Query(db);

        var page1 = await query.GetSubtreeReportAsync(_root, AggregationGranularity.Hourly, null, null, null, 1);
        page1.Items.Single().Period.ShouldBe(_p1);
        page1.NextCursor.ShouldBe(_p1);

        var page2 = await query.GetSubtreeReportAsync(_root, AggregationGranularity.Hourly, null, null, page1.NextCursor, 1);
        page2.Items.Single().Period.ShouldBe(_p2);

        var page3 = await query.GetSubtreeReportAsync(_root, AggregationGranularity.Hourly, null, null, page2.NextCursor, 1);
        page3.Items.ShouldBeEmpty();
        page3.NextCursor.ShouldBeNull();
    }

    // ── Helpers ──

    private async Task SeedAsync(UsageDbContext db)
    {
        db.TenantHierarchy.AddRange(
            new TenantHierarchyReadModel(_root, null, "Reseller", "R", DateTimeOffset.UtcNow),
            new TenantHierarchyReadModel(_child, _root, "Customer", "C", DateTimeOffset.UtcNow),
            new TenantHierarchyReadModel(_unrelated, null, "Root", "U", DateTimeOffset.UtcNow));

        db.UsageAggregates.AddRange(
            Aggregate(_root, _p1, 10, 8, 2),
            Aggregate(_child, _p1, 5, 5, 0),
            Aggregate(_root, _p2, 3, 3, 0),
            Aggregate(_child, _p2, 7, 6, 1),
            Aggregate(_unrelated, _p1, 100, 100, 0));

        await db.SaveChangesAsync();
    }

    private static UsageAggregate Aggregate(Guid tenantId, DateTimeOffset period, long total, long allowed, long denied) =>
        new(Guid.NewGuid(), tenantId, AggregationGranularity.Hourly, period, total, allowed, denied, DateTimeOffset.UtcNow);

    private static UsageReportQuery Query(UsageDbContext db) =>
        new(db, new TenantHierarchyQuery(db));

    private UsageDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);
}
