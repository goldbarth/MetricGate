using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Testcontainers.PostgreSql;
using Usage.Contracts.Events;
using Usage.Infrastructure.Events;
using Usage.Infrastructure.Persistence;

namespace Tests.Usage.Integration.Events;

public sealed class PersistingUsageEventHandlerTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("usage_test")
        .WithUsername("usage")
        .WithPassword("usage_secret")
        .Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    // ── Insert path ──

    [Fact]
    public async Task HandleAsync_NewEvent_InsertsRow()
    {
        var message = MakeMessage();
        await using var db = CreateDbContext();
        var sut = CreateHandler(db);

        await sut.HandleAsync(message);

        await using var assertDb = CreateDbContext();
        var stored = await assertDb.UsageEvents.SingleOrDefaultAsync(e => e.EventId == message.EventId);

        stored.ShouldNotBeNull();
        stored!.TenantId.ShouldBe(message.TenantId);
        stored.ApiKeyId.ShouldBe(message.ApiKeyId);
        stored.Allowed.ShouldBe(message.Allowed);
        stored.Endpoint.ShouldBeNull();
        stored.ResponseTimeMs.ShouldBeNull();
    }

    // ── Skip path (Kafka redelivery) ──

    [Fact]
    public async Task HandleAsync_DuplicateEvent_IsIgnored()
    {
        var message = MakeMessage();
        await using var db = CreateDbContext();
        var sut = CreateHandler(db);

        await sut.HandleAsync(message);
        await sut.HandleAsync(message); // redelivery: same EventId + Timestamp

        await using var assertDb = CreateDbContext();
        var count = await assertDb.UsageEvents.CountAsync(e => e.EventId == message.EventId);

        count.ShouldBe(1);
    }

    // ── Helpers ──

    private static UsageEventMessage MakeMessage() => new(
        EventId: Guid.NewGuid(),
        TenantId: Guid.NewGuid(),
        PlanId: Guid.NewGuid(),
        ApiKeyId: Guid.NewGuid(),
        Allowed: true,
        DenyReason: null,
        OccurredAt: DateTimeOffset.UtcNow);

    private UsageDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);

    private static PersistingUsageEventHandler CreateHandler(UsageDbContext db) =>
        new(db, NullLogger<PersistingUsageEventHandler>.Instance);
}
