using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Testcontainers.PostgreSql;
using Usage.Contracts.PlansChanges;
using Usage.Infrastructure.Hierarchy;
using Usage.Infrastructure.Persistence;

namespace Tests.Usage.Integration.Hierarchy;

public sealed class TenantHierarchyReadModelTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("usage_test")
        .WithUsername("usage")
        .WithPassword("usage_secret")
        .Build();

    private readonly Guid _root = Guid.NewGuid();
    private readonly Guid _reseller = Guid.NewGuid();
    private readonly Guid _customer = Guid.NewGuid();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    // ── Subtree query ──

    [Fact]
    public async Task GetSubtreeAsync_ReturnsRootAndDescendants()
    {
        await SeedTreeAsync();

        await using var db = CreateDbContext();
        var query = new TenantHierarchyQuery(db);

        (await query.GetSubtreeAsync(_root)).Select(t => t.TenantId)
            .ShouldBe(new[] { _root, _reseller, _customer }, ignoreOrder: true);

        (await query.GetSubtreeAsync(_reseller)).Select(t => t.TenantId)
            .ShouldBe(new[] { _reseller, _customer }, ignoreOrder: true);

        (await query.GetSubtreeAsync(_customer)).Select(t => t.TenantId)
            .ShouldBe(new[] { _customer }, ignoreOrder: true);
    }

    // ── Hierarchy change ──

    [Fact]
    public async Task ApplyHierarchyChanged_ReParentsNodeInReadModel()
    {
        await SeedTreeAsync();

        await using (var db = CreateDbContext())
        {
            // Move the customer directly under the root.
            await Projection(db).ApplyHierarchyChangedAsync(
                new TenantHierarchyChangedMessage(_customer, _reseller, _root, DateTimeOffset.UtcNow));
        }

        await using var assertDb = CreateDbContext();
        var query = new TenantHierarchyQuery(assertDb);

        (await query.GetSubtreeAsync(_reseller)).Select(t => t.TenantId)
            .ShouldBe(new[] { _reseller }, ignoreOrder: true); // customer no longer under reseller
        (await query.GetSubtreeAsync(_root)).Select(t => t.TenantId)
            .ShouldBe(new[] { _root, _reseller, _customer }, ignoreOrder: true);
    }

    // ── Delete ──

    [Fact]
    public async Task ApplyDeleted_RemovesNodeFromReadModel()
    {
        await SeedTreeAsync();

        await using (var db = CreateDbContext())
            await Projection(db).ApplyDeletedAsync(new TenantDeletedMessage(_customer, DateTimeOffset.UtcNow));

        await using var assertDb = CreateDbContext();
        var subtree = await new TenantHierarchyQuery(assertDb).GetSubtreeAsync(_root);

        subtree.Select(t => t.TenantId).ShouldBe(new[] { _root, _reseller }, ignoreOrder: true);
    }

    // ── Idempotency ──

    [Fact]
    public async Task ApplyCreated_Redelivered_IsIdempotent()
    {
        var message = new TenantCreatedMessage(_root, null, "Root", "Acme", DateTimeOffset.UtcNow);

        await using (var db = CreateDbContext())
        {
            var projection = Projection(db);
            await projection.ApplyCreatedAsync(message);
            await projection.ApplyCreatedAsync(message); // redelivery
        }

        await using var assertDb = CreateDbContext();
        (await assertDb.TenantHierarchy.CountAsync(t => t.TenantId == _root)).ShouldBe(1);
    }

    // ── Helpers ──

    private async Task SeedTreeAsync()
    {
        await using var db = CreateDbContext();
        var projection = Projection(db);
        var now = DateTimeOffset.UtcNow;

        await projection.ApplyCreatedAsync(new TenantCreatedMessage(_root, null, "Root", "Acme", now));
        await projection.ApplyCreatedAsync(new TenantCreatedMessage(_reseller, _root, "Reseller", "Reseller A", now));
        await projection.ApplyCreatedAsync(new TenantCreatedMessage(_customer, _reseller, "Customer", "Customer X", now));
    }

    private static TenantHierarchyProjection Projection(UsageDbContext db) =>
        new(db, NullLogger<TenantHierarchyProjection>.Instance);

    private UsageDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);
}
