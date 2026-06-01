using Usage.Contracts.PlansChanges;

namespace Usage.Application.Hierarchy;

/// <summary>
/// Applies <c>plans.changes</c> tenant events to the local hierarchy read model.
/// All operations are idempotent so a Kafka redelivery leaves the same state.
/// </summary>
public interface ITenantHierarchyProjection
{
    Task ApplyCreatedAsync(TenantCreatedMessage message, CancellationToken ct = default);

    Task ApplyHierarchyChangedAsync(TenantHierarchyChangedMessage message, CancellationToken ct = default);

    Task ApplyDeletedAsync(TenantDeletedMessage message, CancellationToken ct = default);
}
