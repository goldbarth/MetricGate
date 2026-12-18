using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Testcontainers.PostgreSql;
using Testcontainers.Redpanda;
using Usage.Application.Events;
using Usage.Application.Messaging;
using Usage.Contracts.Events;
using Usage.Infrastructure.Events;
using Usage.Infrastructure.Messaging;
using Usage.Infrastructure.Persistence;

namespace Tests.Usage.Integration.Events;

/// <summary>
/// Drives the real <see cref="UsageEventConsumer"/> against Redpanda + PostgreSQL:
/// a produced usage.events message is persisted, and a redelivery of the same
/// EventId is deduplicated.
/// </summary>
public sealed class UsageEventConsumerEndToEndTests : IAsyncLifetime
{
    private const string Topic = "usage.events";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("usage_test")
        .WithUsername("usage")
        .WithPassword("usage_secret")
        .Build();

    private readonly RedpandaContainer _redpanda =
        new RedpandaBuilder("docker.redpanda.com/redpandadata/redpanda:v22.2.1").Build();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private ServiceProvider _provider = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redpanda.StartAsync());
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<UsageDbContext>(o => o.UseNpgsql(_postgres.GetConnectionString()));
        services.AddScoped<IUsageEventHandler, PersistingUsageEventHandler>();
        _provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redpanda.DisposeAsync().AsTask());
    }

    [Fact]
    public async Task ConsumesProducedEvent_AndDeduplicatesRedelivery()
    {
        var eventId = Guid.NewGuid();
        var payload = Serialize(eventId, out var tenantId);

        // Produce before starting the consumer; it reads from the earliest offset.
        await ProduceAsync(tenantId.ToString(), payload);

        using var consumer = new UsageEventConsumer(
            Options.Create(new KafkaConsumerOptions
            {
                BootstrapServers = _redpanda.GetBootstrapAddress(),
                UsageEventsTopic = Topic,
                ConsumerGroup = $"usage-e2e-{Guid.NewGuid():N}",
                MaxInFlightPerPartition = 100,
            }),
            _provider.GetRequiredService<IServiceScopeFactory>(),
            new ConsumerHeartbeat(),
            NullLogger<UsageEventConsumer>.Instance);

        await consumer.StartAsync(CancellationToken.None);
        try
        {
            var persisted = await WaitUntilAsync(
                async () => await CountAsync(eventId) == 1, TimeSpan.FromSeconds(30));
            persisted.ShouldBeTrue("the produced usage event should be persisted");

            // Redelivery of the same EventId must not create a second row.
            await ProduceAsync(tenantId.ToString(), payload);
            await Task.Delay(TimeSpan.FromSeconds(3));

            (await CountAsync(eventId)).ShouldBe(1);
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }
    }

    // ── Helpers ──

    private static string Serialize(Guid eventId, out Guid tenantId)
    {
        tenantId = Guid.NewGuid();
        var message = new UsageEventMessage(
            EventId: eventId,
            TenantId: tenantId,
            PlanId: Guid.NewGuid(),
            ApiKeyId: Guid.NewGuid(),
            Allowed: true,
            DenyReason: null,
            OccurredAt: DateTimeOffset.UtcNow);

        return JsonSerializer.Serialize(message, Json);
    }

    private async Task ProduceAsync(string key, string value)
    {
        using var producer = new ProducerBuilder<string, string>(
            new ProducerConfig { BootstrapServers = _redpanda.GetBootstrapAddress() }).Build();

        await producer.ProduceAsync(Topic, new Message<string, string> { Key = key, Value = value });
        producer.Flush(TimeSpan.FromSeconds(5));
    }

    private async Task<int> CountAsync(Guid eventId)
    {
        await using var db = CreateDbContext();
        return await db.UsageEvents.CountAsync(e => e.EventId == eventId);
    }

    private static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
                return true;
            await Task.Delay(250);
        }

        return false;
    }

    private UsageDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);
}
