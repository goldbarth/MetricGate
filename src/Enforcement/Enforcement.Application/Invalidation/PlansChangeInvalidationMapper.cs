using System.Text.Json;

namespace Enforcement.Application.Invalidation;

/// <summary>
/// Maps a Plans <c>plans.changes</c> event onto the Redis <see cref="InvalidationMessage"/>
/// the Enforcement invalidation handlers expect (#64). Returns null for events that do not
/// touch the Enforcement cache (e.g. <c>TenantCreated</c>/<c>TenantDeleted</c>), so the bridge
/// can commit and move on. Pure and side-effect free — the bridge owns Kafka and Redis.
/// </summary>
public static class PlansChangeInvalidationMapper
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static InvalidationMessage? Map(PlansChangeEnvelope envelope) =>
        envelope.EventType switch
        {
            PlansChangeEventTypes.TenantHierarchyChanged =>
                Build(InvalidationEventType.TenantHierarchyChanged,
                    new TenantHierarchyChangedOut(Payload<TenantHierarchyChangedIn>(envelope).TenantId)),

            PlansChangeEventTypes.ApiKeyRevoked =>
                Build(InvalidationEventType.ApiKeyRevoked,
                    new ApiKeyRevokedOut(Payload<ApiKeyRevokedIn>(envelope).KeyHash)),

            PlansChangeEventTypes.PlanUpdated =>
                Build(InvalidationEventType.PlanUpdated,
                    new PlanUpdatedOut(Payload<PlanUpdatedIn>(envelope).PlanId)),

            _ => null,
        };

    private static InvalidationMessage Build<T>(string eventType, T payload) =>
        new(eventType, JsonSerializer.Serialize(payload));

    private static T Payload<T>(PlansChangeEnvelope envelope) =>
        envelope.Payload.Deserialize<T>(Json)
        ?? throw new JsonException($"Empty payload for {envelope.EventType}.");

    // Incoming Plans event fields the mapper reads (subset of the full contract events).
    private sealed record TenantHierarchyChangedIn(Guid TenantId);
    private sealed record ApiKeyRevokedIn(string KeyHash);
    private sealed record PlanUpdatedIn(Guid PlanId);

    // Outgoing payloads, shaped to match what the Redis-side invalidation handlers expect.
    private sealed record TenantHierarchyChangedOut(Guid TenantId);
    private sealed record ApiKeyRevokedOut(string ApiKeyHash);
    private sealed record PlanUpdatedOut(Guid PlanId);
}
