using Confluent.Kafka;
using Enforcement.Application.Messaging;
using Enforcement.Domain.Events;
using Enforcement.Domain.Outbox;
using Enforcement.Infrastructure.Events;
using Enforcement.Infrastructure.Persistence;
using Enforcement.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Testcontainers.PostgreSql;
using Testcontainers.Redpanda;
using Application = Enforcement.Application.Messaging;

namespace Tests.Enforcement.Integration.Messaging;

public sealed class KafkaOutageToleranceTests : IAsyncLifetime
{
    private const string Topic = "usage.events";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:15.1")
        .WithDatabase("enforcement_test")
        .WithUsername("enforcement")
        .WithPassword("enforcement_secret")
        .Build();

    private readonly RedpandaContainer _redpanda = new RedpandaBuilder(
        "docker.redpanda.com/redpandadata/redpanda:v22.2.1").Build();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redpanda.StartAsync());
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() =>
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redpanda.DisposeAsync().AsTask());

    // ── Outbox buffer ──

    [Fact]
    public async Task PublishAsync_KafkaDown_BuffersEventInOutbox()
    {
        await using var db = CreateDbContext();
        var sut = BuildPublisher(db, new ThrowingKafkaProducer());

        await sut.PublishAsync(MakeEvent());

        var count = await db.OutboxEntries.CountAsync(e => e.Status == OutboxStatus.Pending);
        count.ShouldBe(1);
    }

    [Fact]
    public async Task PublishAsync_KafkaDown_BufferFull_DropsEvent()
    {
        await using var setupDb = CreateDbContext();
        await setupDb.OutboxEntries.AddAsync(MakeOutboxEntry());
        await setupDb.SaveChangesAsync();

        await using var db = CreateDbContext();
        var sut = BuildPublisher(db, new ThrowingKafkaProducer(), maxBufferSize: 1);

        await sut.PublishAsync(MakeEvent()); // should be dropped — buffer full

        var count = await db.OutboxEntries.CountAsync(e => e.Status == OutboxStatus.Pending);
        count.ShouldBe(1); // only the pre-populated entry, nothing added
    }

    // ── Recovery drain ──

    [Fact]
    public async Task OutboxPublisher_OnKafkaRecovery_DrainsEventsToKafkaInOrder()
    {
        var payloads = new[] { """{"seq":1}""", """{"seq":2}""", """{"seq":3}""" };

        await using var setupDb = CreateDbContext();
        for (var i = 0; i < payloads.Length; i++)
        {
            await setupDb.OutboxEntries.AddAsync(new OutboxEntry(
                Guid.NewGuid(), "UsageEvent", payloads[i],
                DateTimeOffset.UtcNow.AddSeconds(i - 10),
                partitionKey: "tenant-drain-test"));
        }
        await setupDb.SaveChangesAsync();

        await using var publishDb = CreateDbContext();
        using var producer = new TestKafkaProducer(_redpanda.GetBootstrapAddress());
        var batchPublisher = new Application.UsageEventOutboxPublisher(
            new OutboxRepository(publishDb),
            producer,
            Options.Create(new KafkaOptions { UsageEventsTopic = Topic }),
            NullLogger<Application.UsageEventOutboxPublisher>.Instance);

        var published = await batchPublisher.ProcessBatchAsync(3);

        published.ShouldBe(3);

        await using var assertDb = CreateDbContext();
        var done = await assertDb.OutboxEntries.CountAsync(e => e.Status == OutboxStatus.Done);
        done.ShouldBe(3);

        var messages = ConsumeMessages(_redpanda.GetBootstrapAddress(), Topic, 3, TimeSpan.FromSeconds(10));
        messages.Count.ShouldBe(3);
        for (var i = 0; i < payloads.Length; i++)
            messages[i].ShouldContain(payloads[i]);
    }

    // ── Helpers ──

    private EnforcementDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<EnforcementDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);

    private static OutboxUsageEventPublisher BuildPublisher(
        EnforcementDbContext db,
        IKafkaProducer producer,
        int maxBufferSize = 10_000) =>
        new(producer,
            new OutboxRepository(db),
            Options.Create(new KafkaOptions { UsageEventsTopic = Topic, MaxBufferSize = maxBufferSize }),
            NullLogger<OutboxUsageEventPublisher>.Instance);

    private static UsageEvent MakeEvent() => new(
        EventId: Guid.NewGuid(),
        TenantId: Guid.NewGuid(),
        PlanId: Guid.NewGuid(),
        ApiKeyId: Guid.NewGuid(),
        Allowed: true,
        DenyReason: null,
        OccurredAt: DateTimeOffset.UtcNow);

    private static OutboxEntry MakeOutboxEntry() =>
        new(Guid.NewGuid(), "UsageEvent", "{}", DateTimeOffset.UtcNow, partitionKey: "test");

    private static List<string> ConsumeMessages(
        string bootstrapServers, string topic, int expected, TimeSpan timeout)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = $"test-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };

        using var consumer = new ConsumerBuilder<Ignore, string>(config).Build();
        consumer.Subscribe(topic);

        var messages = new List<string>();
        using var cts = new CancellationTokenSource(timeout);

        try
        {
            while (messages.Count < expected)
            {
                var result = consumer.Consume(cts.Token);
                if (result?.Message != null)
                    messages.Add(result.Message.Value);
            }
        }
        catch (OperationCanceledException) { }

        consumer.Close();
        return messages;
    }

    private sealed class ThrowingKafkaProducer : IKafkaProducer
    {
        public Task PublishAsync(
            string topic, string? partitionKey, string payload, string? traceParent = null, CancellationToken ct = default) =>
            throw new InvalidOperationException("Kafka unavailable");
    }

    private sealed class TestKafkaProducer(string bootstrapServers) : IKafkaProducer, IDisposable
    {
        private readonly IProducer<string?, string> _producer =
            new ProducerBuilder<string?, string>(
                new ProducerConfig { BootstrapServers = bootstrapServers }).Build();

        public async Task PublishAsync(
            string topic, string? partitionKey, string payload, string? traceParent = null, CancellationToken ct = default)
        {
            await _producer.ProduceAsync(topic,
                new Message<string?, string> { Key = partitionKey, Value = payload }, ct);
        }

        public void Dispose() => _producer.Dispose();
    }
}
