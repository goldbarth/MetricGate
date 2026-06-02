namespace Enforcement.Application.Invalidation;

/// <summary>
/// The <c>eventType</c> discriminator values Plans publishes on <c>plans.changes</c>
/// (Plans writes <c>nameof(&lt;Event&gt;)</c>). The bridge maps the cache-relevant ones onto
/// <see cref="InvalidationEventType"/>; the rest are ignored.
/// </summary>
public static class PlansChangeEventTypes
{
    public const string TenantHierarchyChanged = "TenantHierarchyChangedEvent";
    public const string ApiKeyRevoked = "ApiKeyRevokedEvent";
    public const string PlanUpdated = "PlanUpdatedEvent";
}
