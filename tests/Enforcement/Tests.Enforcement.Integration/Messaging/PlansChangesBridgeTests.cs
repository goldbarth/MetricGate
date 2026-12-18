using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Enforcement.Application.Invalidation;
using Enforcement.Infrastructure.Invalidation;
using Enforcement.Infrastructure.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using StackExchange.Redis;
using Testcontainers.Redis;
using Testcontainers.Redpanda;

namespace Tests.Enforcement.Integration.Messaging;

/// <summary>
/// Exercises the #64 bridge against real Kafka and Redis: a Plans event produced to
/// <c>plans.changes</c> is consumed by the live <see cref="PlansChangesInvalidationBridge"/>,
/// republished to the Redis <c>metricgate:invalidations</c> channel, and evicts the matching
/// cache entry via the live <see cref="InvalidationSubscriber"/> (#31). This is #42's "plan
/// change propagation via Pub/Sub" re-tested against the real bridge instead of a hand-rolled
/// in-test Redis publish.
/// </summary>
public sealed class PlansChangesBridgeTests : IAsyncLifetime
{
    private const string Topic = "plans.changes";

    private readonly RedisContainer _redisContainer = new RedisBuilder("redis:7-alpine").Build();
    private readonly RedpandaContainer _redpanda = new RedpandaBuilder(
        "docker.redpanda.com/redpandadata/redpanda:v22.2.1").Build();

    private readonly ConcurrentQueue<string> _published = new();

    private IConnectionMultiplexer _redis = null!;
    private IProducer<string?, string> _producer = null!;
    private PlansChangesInvalidationBridge _bridge = null!;
    private InvalidationSubscriber _subscriber = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_redisContainer.StartAsync(), _redpanda.StartAsync());
        _redis = await ConnectionMultiplexer.ConnectAsync(_redisContainer.GetConnectionString());

        // Capture everything the bridge republishes, so the channel-level mapping can be asserted
        // independently of the handler eviction. Subscribed before any produce — Redis pub/sub
        // has no backlog, so a late subscriber would miss messages.
        await _redis.GetSubscriber().SubscribeAsync(
            RedisChannel.Literal(InvalidationSubscriber.Channel),
            (_, v) => { if (v.HasValue) _published.Enqueue((string)v!); });

        // The #31 eviction side, running for real so the end-to-end path is Kafka → Redis → handler.
        _subscriber = new InvalidationSubscriber(
            _redis,
            new IInvalidationHandler[]
            {
                new PlanUpdatedHandler(_redis, NullLogger<PlanUpdatedHandler>.Instance),
                new ApiKeyRevokedHandler(_redis, NullLogger<ApiKeyRevokedHandler>.Instance),
                new TenantHierarchyChangedHandler(_redis, NullLogger<TenantHierarchyChangedHandler>.Instance),
            },
            NullLogger<InvalidationSubscriber>.Instance);
        await _subscriber.StartAsync(CancellationToken.None); // returns once subscribed

        _producer = new ProducerBuilder<string?, string>(
            new ProducerConfig { BootstrapServers = _redpanda.GetBootstrapAddress() }).Build();

        _bridge = new PlansChangesInvalidationBridge(
            _redis,
            Options.Create(new PlansChangesOptions
            {
                BootstrapServers = _redpanda.GetBootstrapAddress(),
                Topic = Topic,
                ConsumerGroup = $"enforcement-bridge-test-{Guid.NewGuid()}",
            }),
            NullLogger<PlansChangesInvalidationBridge>.Instance);
        await _bridge.StartAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await _bridge.StopAsync(CancellationToken.None);
        await _subscriber.StopAsync(CancellationToken.None);
        _producer.Dispose();
        await _redis.DisposeAsync();
        await Task.WhenAll(_redpanda.DisposeAsync().AsTask(), _redisContainer.DisposeAsync().AsTask());
    }

    // ── Channel-level mapping over real Kafka + Redis ──

    [Fact]
    public async Task TenantHierarchyChanged_RepublishedToRedisChannel()
    {
        var tenantId = Guid.NewGuid();
        await ProduceAsync("TenantHierarchyChangedEvent", new
        {
            TenantId = tenantId,
            OldParentTenantId = Guid.NewGuid(),
            NewParentTenantId = Guid.NewGuid(),
            ChangedAt = DateTimeOffset.UtcNow,
        }, tenantId.ToString());

        var message = await WaitForPublishedAsync(
            m => m.EventType == InvalidationEventType.TenantHierarchyChanged
                 && m.Payload.Contains(tenantId.ToString()));

        message.ShouldNotBeNull();
    }

    [Fact]
    public async Task ApiKeyRevoked_RepublishedToRedisChannel()
    {
        const string keyHash = "abc123abc123abc123abc123abc12300";
        var tenantId = Guid.NewGuid();
        await ProduceAsync("ApiKeyRevokedEvent", new
        {
            KeyId = Guid.NewGuid(),
            TenantId = tenantId,
            KeyHash = keyHash,
            RevokedAt = DateTimeOffset.UtcNow,
        }, tenantId.ToString());

        var message = await WaitForPublishedAsync(
            m => m.EventType == InvalidationEventType.ApiKeyRevoked && m.Payload.Contains(keyHash));

        message.ShouldNotBeNull();
    }

    [Fact]
    public async Task PlanUpdated_RepublishedToRedisChannel()
    {
        var planId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        await ProduceAsync("PlanUpdatedEvent", new
        {
            PlanId = planId,
            OwnerTenantId = tenantId,
            MonthlyQuota = 1000L,
            RateLimitCapacity = 10,
            RefillRatePerSecond = 1.5,
            UpdatedAt = DateTimeOffset.UtcNow,
        }, tenantId.ToString());

        var message = await WaitForPublishedAsync(
            m => m.EventType == InvalidationEventType.PlanUpdated && m.Payload.Contains(planId.ToString()));

        message.ShouldNotBeNull();
    }

    [Fact]
    public async Task UnrelatedEvent_NotRepublished()
    {
        var tenantId = Guid.NewGuid();
        await ProduceAsync("TenantCreatedEvent", new { TenantId = tenantId }, tenantId.ToString());

        // Use a sentinel PlanUpdated produced afterwards on the same partition: once it shows up,
        // the earlier TenantCreated has certainly been processed, so its absence is conclusive.
        var planId = Guid.NewGuid();
        await ProduceAsync("PlanUpdatedEvent", new
        {
            PlanId = planId,
            OwnerTenantId = tenantId,
            MonthlyQuota = 1000L,
            RateLimitCapacity = 10,
            RefillRatePerSecond = 1.5,
            UpdatedAt = DateTimeOffset.UtcNow,
        }, tenantId.ToString());

        await WaitForPublishedAsync(m => m.Payload.Contains(planId.ToString()));

        _published.ShouldNotContain(raw => raw.Contains(tenantId.ToString())
                                           && !raw.Contains(planId.ToString()));
    }

    // ── End-to-end eviction: Kafka → Redis → handler (AC#1) ──

    [Fact]
    public async Task PlanUpdated_EvictsTaggedCacheEntryEndToEnd()
    {
        var db = _redis.GetDatabase();
        var planId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cacheKey = $"plan:resolution:{Guid.NewGuid():N}";
        var tagKey = $"tag:plan:{planId}";

        await db.StringSetAsync(cacheKey, "cached-resolution");
        await db.SetAddAsync(tagKey, cacheKey);

        await ProduceAsync("PlanUpdatedEvent", new
        {
            PlanId = planId,
            OwnerTenantId = tenantId,
            MonthlyQuota = 1000L,
            RateLimitCapacity = 10,
            RefillRatePerSecond = 1.5,
            UpdatedAt = DateTimeOffset.UtcNow,
        }, tenantId.ToString());

        var evicted = await WaitUntilAsync(async () => !await db.KeyExistsAsync(cacheKey));

        evicted.ShouldBeTrue();
        (await db.KeyExistsAsync(tagKey)).ShouldBeFalse();
    }

    // ── Trace context propagation: Kafka header → Redis → invalidation span (#63) ──

    [Fact]
    public async Task TraceContext_PropagatesFromKafkaHeaderToInvalidationSpan()
    {
        // A unique trace-id so the captured invalidation span can be matched unambiguously even
        // though the shared bridge/subscriber also process other tests' messages.
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        var traceParent = $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-01";

        var captured = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = captured.Add,
        };
        ActivitySource.AddActivityListener(listener);

        var planId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        await ProduceAsync("PlanUpdatedEvent", new
        {
            PlanId = planId,
            OwnerTenantId = tenantId,
            MonthlyQuota = 1000L,
            RateLimitCapacity = 10,
            RefillRatePerSecond = 1.5,
            UpdatedAt = DateTimeOffset.UtcNow,
        }, tenantId.ToString(), traceParent);

        // The subscriber-side eviction span carries the trace-id injected on the Kafka header,
        // proving it survived Kafka → bridge consume span → Redis message → subscriber restore.
        var span = await WaitForActivityAsync(captured,
            a => a.OperationName == "metricgate:invalidations process"
                 && a.TraceId.ToHexString() == traceId);

        span.ShouldNotBeNull();
        span.TraceId.ToHexString().ShouldBe(traceId);
        // Parented on (linked to) the originating trace, not a new root span.
        span.ParentSpanId.ToHexString().ShouldNotBe("0000000000000000");
    }

    // ── Helpers ──

    private async Task ProduceAsync(string eventType, object payload, string partitionKey, string? traceParent = null)
    {
        // Mirror the exact envelope Plans' OutboxPublisher emits: lowercase eventType/payload.
        var envelope = JsonSerializer.Serialize(new { eventType, payload });
        var message = new Message<string?, string> { Key = partitionKey, Value = envelope };

        if (traceParent is not null)
        {
            // Mirror the W3C traceparent header Plans' KafkaProducer stamps on each message (#53).
            message.Headers = new Headers { { "traceparent", Encoding.UTF8.GetBytes(traceParent) } };
        }

        await _producer.ProduceAsync(Topic, message);
    }

    private async Task<InvalidationMessage?> WaitForPublishedAsync(Func<InvalidationMessage, bool> predicate)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(30))
        {
            foreach (var raw in _published.ToArray())
            {
                var message = JsonSerializer.Deserialize<InvalidationMessage>(raw);
                if (message is not null && predicate(message))
                    return message;
            }

            await Task.Delay(200);
        }

        return null;
    }

    private static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (await condition())
                return true;

            await Task.Delay(200);
        }

        return false;
    }

    private static async Task<Activity?> WaitForActivityAsync(
        ConcurrentBag<Activity> captured, Func<Activity, bool> predicate)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(30))
        {
            foreach (var activity in captured)
            {
                if (predicate(activity))
                    return activity;
            }

            await Task.Delay(200);
        }

        return null;
    }
}
