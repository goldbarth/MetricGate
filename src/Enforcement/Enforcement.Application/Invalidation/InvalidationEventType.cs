namespace Enforcement.Application.Invalidation;

public static class InvalidationEventType
{
    public const string PlanUpdated = "PlanUpdated";
    public const string ApiKeyRevoked = "ApiKeyRevoked";
    public const string TenantHierarchyChanged = "TenantHierarchyChanged";
}
