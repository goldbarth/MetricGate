using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Plans.Application.ApiKeys;
using Plans.Application.Messaging;
using Plans.Application.Tenants;
using Plans.Contracts.ApiKeys;
using Plans.Contracts.Tenants;
using Plans.Domain.ApiKeys;
using Plans.Domain.Tenants;
using Shouldly;
using Tests.Plans.Integration.Infrastructure;

namespace Tests.Plans.Integration.Outbox;

[Collection("Plans Integration")]
public sealed class OutboxPublisherIntegrationTests(PlansWebApplicationFactory factory)
{
    private T Sut<T>() where T : notnull =>
        factory.Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    private async Task<Guid> CreateTenantAsync(string suffix = "")
    {
        var svc = Sut<TenantService>();
        var root = await svc.CreateAsync(new CreateTenantRequest($"Root-OB-{suffix}{Guid.NewGuid():N}", "Root", null));
        return root.Id;
    }

    // ── Outbox: event reaches Kafka ────────────────────────────────────────────

    [Fact]
    public async Task RevokeKey_OutboxEntryPublishedToKafka()
    {
        var tenantId = await CreateTenantAsync("Pub");
        var keyResp = await Sut<ApiKeyService>().CreateAsync(
            new TenantId(tenantId),
            new CreateApiKeyRequest(null, null));

        await Sut<ApiKeyService>().RevokeAsync(new ApiKeyId(keyResp.Id));

        var published = await Sut<OutboxPublisher>().ProcessBatchAsync(10);
        published.ShouldBeGreaterThan(0);

        // The topic also carries TenantCreatedEvents (and other tests' messages),
        // so assert on this key's specific revoke rather than the first message.
        var messages = await ConsumeAsync("plans.changes", count: int.MaxValue, TimeSpan.FromSeconds(10));
        messages.ShouldContain(m => m.Contains("ApiKeyRevokedEvent") && m.Contains(keyResp.Id.ToString()));
    }

    // ── Outbox: ordering preserved per tenant ─────────────────────────────────

    [Fact]
    public async Task MultipleRevokes_PublishedInCreationOrder()
    {
        var tenantId = await CreateTenantAsync("Ord");
        var svc = Sut<ApiKeyService>();
        var tid = new TenantId(tenantId);

        var key1 = await svc.CreateAsync(tid, new CreateApiKeyRequest(null, null));
        var key2 = await svc.CreateAsync(tid, new CreateApiKeyRequest(null, null));
        var key3 = await svc.CreateAsync(tid, new CreateApiKeyRequest(null, null));

        await svc.RevokeAsync(new ApiKeyId(key1.Id));
        await svc.RevokeAsync(new ApiKeyId(key2.Id));
        await svc.RevokeAsync(new ApiKeyId(key3.Id));

        // Batch also includes the TenantCreatedEvent from tenant setup.
        var published = await Sut<OutboxPublisher>().ProcessBatchAsync(10);
        published.ShouldBeGreaterThanOrEqualTo(3);

        // Read the topic and locate this tenant's three revokes; same partition key
        // (tenant id) means their relative order is preserved.
        var messages = await ConsumeAsync("plans.changes", count: int.MaxValue, timeout: TimeSpan.FromSeconds(15));
        var revokes = messages.Where(m => m.Contains("ApiKeyRevokedEvent")).ToList();

        var idx1 = revokes.FindIndex(m => m.Contains(key1.Id.ToString()));
        var idx2 = revokes.FindIndex(m => m.Contains(key2.Id.ToString()));
        var idx3 = revokes.FindIndex(m => m.Contains(key3.Id.ToString()));

        idx1.ShouldBeGreaterThanOrEqualTo(0);
        (idx1 < idx2 && idx2 < idx3).ShouldBeTrue();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private Task<List<string>> ConsumeAsync(string topic, int count, TimeSpan timeout)
    {
        return Task.Run(() =>
        {
            var config = new ConsumerConfig
            {
                BootstrapServers = factory.KafkaBootstrapServers,
                GroupId = $"test-consumer-{Guid.NewGuid():N}",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            using var consumer = new ConsumerBuilder<string?, string>(config).Build();
            consumer.Subscribe(topic);

            var results = new List<string>();
            var deadline = DateTime.UtcNow + timeout;

            while (results.Count < count && DateTime.UtcNow < deadline)
            {
                var result = consumer.Consume(deadline - DateTime.UtcNow);
                if (result?.Message?.Value is { } value)
                    results.Add(value);
            }

            consumer.Close();
            return results;
        });
    }
}
