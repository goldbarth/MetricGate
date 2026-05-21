using NSubstitute;
using Plans.Application.Tenants;
using Plans.Domain.Exceptions;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Tenants;

public sealed class TenantHierarchyServiceTests
{
    private readonly ITenantRepository _repository = Substitute.For<ITenantRepository>();
    private readonly TenantHierarchyService _sut;

    public TenantHierarchyServiceTests()
    {
        _sut = new TenantHierarchyService(_repository);
    }

    // ── Depth ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Depth3_Succeeds()
    {
        // Parent chain [Root, Reseller, SubReseller(=parent)] → count 3 → new tenant sits at depth 3 (valid)
        var parentId = TenantId.New();
        _repository.GetAncestorChainAsync(parentId).Returns(Chain(TenantId.New(), TenantId.New(), parentId));

        await Should.NotThrowAsync(() =>
            _sut.ValidateParentAssignmentAsync(
                TenantId.New(), TenantType.Customer,
                parentId, TenantType.Reseller));
    }

    [Fact]
    public async Task Depth4_Throws_DepthExceeded()
    {
        // Parent chain [Root, Reseller, SubReseller, Customer(=parent)] → count 4 → new tenant would exceed depth 3
        var parentId = TenantId.New();
        _repository.GetAncestorChainAsync(parentId).Returns(Chain(TenantId.New(), TenantId.New(), TenantId.New(), parentId));

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.ValidateParentAssignmentAsync(
                TenantId.New(), TenantType.Customer,
                parentId, TenantType.SubReseller));

        ex.Code.ShouldBe("tenant.depth_exceeded");
    }

    // ── Cycle ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task DirectCycle_SelfAsParent_Throws()
    {
        var id = TenantId.New();

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.ValidateParentAssignmentAsync(
                id, TenantType.Reseller,
                id, TenantType.Root));

        ex.Code.ShouldBe("tenant.cycle");
    }

    [Fact]
    public async Task IndirectCycle_TenantInAncestorChain_Throws()
    {
        var newTenantId = TenantId.New();
        var parentId = TenantId.New();

        // Parent's ancestor chain already contains newTenantId → indirect cycle
        _repository.GetAncestorChainAsync(parentId).Returns(Chain(TenantId.New(), newTenantId, parentId));

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.ValidateParentAssignmentAsync(
                newTenantId, TenantType.Reseller,
                parentId, TenantType.Reseller));

        ex.Code.ShouldBe("tenant.cycle");
    }

    // ── Type consistency ─────────────────────────────────────────────────────

    [Fact]
    public async Task RootWithParent_Throws()
    {
        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.ValidateParentAssignmentAsync(
                TenantId.New(), TenantType.Root,
                TenantId.New(), TenantType.Root));

        ex.Code.ShouldBe("tenant.root_cannot_have_parent");
    }

    [Fact]
    public async Task CustomerUnderCustomer_Throws()
    {
        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.ValidateParentAssignmentAsync(
                TenantId.New(), TenantType.Customer,
                TenantId.New(), TenantType.Customer));

        ex.Code.ShouldBe("tenant.invalid_parent_type");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static IReadOnlyList<TenantId> Chain(params TenantId[] ids) => ids;
}
