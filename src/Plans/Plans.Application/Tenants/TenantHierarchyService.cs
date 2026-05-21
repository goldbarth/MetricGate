using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;

namespace Plans.Application.Tenants;

public sealed class TenantHierarchyService(ITenantRepository repository)
{
    public const int MaxHierarchyDepth = 3;

    /// <summary>
    /// Validates that assigning <paramref name="parentId"/> as parent of <paramref name="newTenantId"/>
    /// does not violate depth, cycle, or type-consistency constraints.
    /// </summary>
    public async Task ValidateParentAssignmentAsync(
        TenantId newTenantId,
        TenantType newTenantType,
        TenantId parentId,
        TenantType parentType,
        CancellationToken ct = default)
    {
        ValidateTypeConsistency(newTenantType, parentType);

        if (newTenantId == parentId)
            throw new DomainException("tenant.cycle", "A tenant cannot be its own parent.");

        var parentChain = await repository.GetAncestorChainAsync(parentId, ct);

        if (parentChain.Contains(newTenantId))
            throw new DomainException("tenant.cycle", "Assigning this parent would create a cycle.");

        // parentChain includes the parent itself; new tenant depth = parentChain.Count (levels under root).
        if (parentChain.Count > MaxHierarchyDepth)
            throw new DomainException("tenant.depth_exceeded",
                $"Maximum hierarchy depth of {MaxHierarchyDepth} would be exceeded.");
    }

    private static void ValidateTypeConsistency(TenantType newType, TenantType parentType)
    {
        if (newType == TenantType.Root)
            throw new DomainException("tenant.root_cannot_have_parent",
                "Root tenants cannot have a parent.");

        if (newType == TenantType.Customer && parentType == TenantType.Customer)
            throw new DomainException("tenant.invalid_parent_type",
                "A Customer tenant cannot have a Customer as parent.");
    }
}
