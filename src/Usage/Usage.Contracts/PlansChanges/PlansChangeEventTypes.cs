namespace Usage.Contracts.PlansChanges;

/// <summary>
/// The <c>eventType</c> discriminator values published by Plans on
/// <c>plans.changes</c> (Plans writes <c>nameof(&lt;Event&gt;)</c>).
/// </summary>
public static class PlansChangeEventTypes
{
    public const string TenantCreated = "TenantCreatedEvent";
    public const string TenantHierarchyChanged = "TenantHierarchyChangedEvent";
    public const string TenantDeleted = "TenantDeletedEvent";
}
