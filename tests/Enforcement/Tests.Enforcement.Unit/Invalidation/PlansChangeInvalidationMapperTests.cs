using System.Text.Json;
using Enforcement.Application.Invalidation;
using Shouldly;

namespace Tests.Enforcement.Unit.Invalidation;

public sealed class PlansChangeInvalidationMapperTests
{
    // ── Cache-relevant events map onto the handler contracts ──

    [Fact]
    public void Map_TenantHierarchyChanged_MapsToTenantId()
    {
        var tenantId = Guid.NewGuid();
        var envelope = Envelope("TenantHierarchyChangedEvent", new
        {
            TenantId = tenantId,
            OldParentTenantId = Guid.NewGuid(),
            NewParentTenantId = Guid.NewGuid(),
            ChangedAt = DateTimeOffset.UtcNow,
        });

        var message = PlansChangeInvalidationMapper.Map(envelope);

        message.ShouldNotBeNull();
        message.EventType.ShouldBe(InvalidationEventType.TenantHierarchyChanged);
        Field(message.Payload, "TenantId").ShouldBe(tenantId.ToString());
    }

    [Fact]
    public void Map_ApiKeyRevoked_MapsToApiKeyHash()
    {
        const string keyHash = "deadbeefdeadbeefdeadbeefdeadbeef";
        var envelope = Envelope("ApiKeyRevokedEvent", new
        {
            KeyId = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            KeyHash = keyHash,
            RevokedAt = DateTimeOffset.UtcNow,
        });

        var message = PlansChangeInvalidationMapper.Map(envelope);

        message.ShouldNotBeNull();
        message.EventType.ShouldBe(InvalidationEventType.ApiKeyRevoked);
        Field(message.Payload, "ApiKeyHash").ShouldBe(keyHash);
    }

    [Fact]
    public void Map_PlanUpdated_MapsToPlanId()
    {
        var planId = Guid.NewGuid();
        var envelope = Envelope("PlanUpdatedEvent", new
        {
            PlanId = planId,
            OwnerTenantId = Guid.NewGuid(),
            MonthlyQuota = 1000L,
            RateLimitCapacity = 10,
            RefillRatePerSecond = 1.5,
            UpdatedAt = DateTimeOffset.UtcNow,
        });

        var message = PlansChangeInvalidationMapper.Map(envelope);

        message.ShouldNotBeNull();
        message.EventType.ShouldBe(InvalidationEventType.PlanUpdated);
        Field(message.Payload, "PlanId").ShouldBe(planId.ToString());
    }

    // ── Non-cache events are ignored ──

    [Theory]
    [InlineData("TenantCreatedEvent")]
    [InlineData("TenantDeletedEvent")]
    [InlineData("SomethingElseEvent")]
    public void Map_UnrelatedEvent_ReturnsNull(string eventType)
    {
        var envelope = Envelope(eventType, new { TenantId = Guid.NewGuid() });

        PlansChangeInvalidationMapper.Map(envelope).ShouldBeNull();
    }

    private static PlansChangeEnvelope Envelope(string eventType, object payload) =>
        new(eventType, JsonSerializer.SerializeToElement(payload));

    private static string Field(string payloadJson, string property) =>
        JsonDocument.Parse(payloadJson).RootElement.GetProperty(property).GetString()!;
}
