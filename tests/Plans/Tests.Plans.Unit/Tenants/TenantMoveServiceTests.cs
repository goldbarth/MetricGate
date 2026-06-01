using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Plans.Application.Tenants;
using Plans.Contracts.Tenants;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Tenants;

public sealed class TenantMoveServiceTests
{
    private readonly ITenantRepository _repository = Substitute.For<ITenantRepository>();
    private readonly IOutboxRepository _outbox = Substitute.For<IOutboxRepository>();
    private readonly TenantMoveService _sut;

    public TenantMoveServiceTests()
    {
        var hierarchyService = new TenantHierarchyService(_repository);
        _sut = new TenantMoveService(_repository, hierarchyService, _outbox, NullLogger<TenantMoveService>.Instance);
    }

    // ── Success ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Move_Success_CommitsAndClearsEvents()
    {
        var tenantId = TenantId.New();
        var newParentId = TenantId.New();

        var tenant = new Tenant(tenantId, TenantType.Reseller, "R", DateTimeOffset.UtcNow, TenantId.New());
        var newParent = new Tenant(newParentId, TenantType.Root, "Root", DateTimeOffset.UtcNow);

        _repository.FindAndLockForUpdateAsync(tenantId).Returns(tenant);
        _repository.FindAsync(newParentId).Returns(newParent);
        _repository.GetAncestorChainAsync(newParentId).Returns(Chain(newParentId));

        await _sut.MoveAsync(tenantId.Value, new MoveTenantRequest(newParentId.Value));

        await _repository.Received(1).CommitMoveAsync();
        tenant.ParentId.ShouldBe(newParentId);
        tenant.DomainEvents.ShouldBeEmpty();
    }

    // ── Not found ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Move_TenantNotFound_Throws()
    {
        _repository.FindAndLockForUpdateAsync(Arg.Any<TenantId>()).Returns((Tenant?)null);

        await Should.ThrowAsync<NotFoundException>(() =>
            _sut.MoveAsync(Guid.NewGuid(), new MoveTenantRequest(Guid.NewGuid())));
    }

    [Fact]
    public async Task Move_NewParentNotFound_Throws()
    {
        var tenantId = TenantId.New();
        var tenant = new Tenant(tenantId, TenantType.Reseller, "R", DateTimeOffset.UtcNow);

        _repository.FindAndLockForUpdateAsync(tenantId).Returns(tenant);
        _repository.FindAsync(Arg.Any<TenantId>()).Returns((Tenant?)null);

        await Should.ThrowAsync<NotFoundException>(() =>
            _sut.MoveAsync(tenantId.Value, new MoveTenantRequest(Guid.NewGuid())));
    }

    // ── Hierarchy violations ──────────────────────────────────────────────────

    [Fact]
    public async Task Move_DepthExceeded_Throws()
    {
        var tenantId = TenantId.New();
        var newParentId = TenantId.New();

        var tenant = new Tenant(tenantId, TenantType.Customer, "C", DateTimeOffset.UtcNow);
        var newParent = new Tenant(newParentId, TenantType.SubReseller, "Sub", DateTimeOffset.UtcNow);

        _repository.FindAndLockForUpdateAsync(tenantId).Returns(tenant);
        _repository.FindAsync(newParentId).Returns(newParent);
        // Chain of 4 → new tenant would exceed MaxHierarchyDepth
        _repository.GetAncestorChainAsync(newParentId).Returns(Chain(TenantId.New(), TenantId.New(), TenantId.New(), newParentId));

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.MoveAsync(tenantId.Value, new MoveTenantRequest(newParentId.Value)));

        ex.Code.ShouldBe("tenant.depth_exceeded");
        await _repository.DidNotReceive().CommitMoveAsync();
    }

    [Fact]
    public async Task Move_Cycle_Throws()
    {
        var tenantId = TenantId.New();
        var newParentId = TenantId.New();

        var tenant = new Tenant(tenantId, TenantType.Reseller, "R", DateTimeOffset.UtcNow);
        var newParent = new Tenant(newParentId, TenantType.SubReseller, "Sub", DateTimeOffset.UtcNow);

        _repository.FindAndLockForUpdateAsync(tenantId).Returns(tenant);
        _repository.FindAsync(newParentId).Returns(newParent);
        // newParentId's ancestor chain includes tenantId → indirect cycle
        _repository.GetAncestorChainAsync(newParentId).Returns(Chain(TenantId.New(), tenantId, newParentId));

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.MoveAsync(tenantId.Value, new MoveTenantRequest(newParentId.Value)));

        ex.Code.ShouldBe("tenant.cycle");
        await _repository.DidNotReceive().CommitMoveAsync();
    }

    [Fact]
    public async Task Move_SelfAsParent_Throws()
    {
        var tenantId = TenantId.New();
        var tenant = new Tenant(tenantId, TenantType.Reseller, "R", DateTimeOffset.UtcNow);
        var newParent = new Tenant(tenantId, TenantType.Reseller, "R", DateTimeOffset.UtcNow);

        _repository.FindAndLockForUpdateAsync(tenantId).Returns(tenant);
        _repository.FindAsync(tenantId).Returns(newParent);

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.MoveAsync(tenantId.Value, new MoveTenantRequest(tenantId.Value)));

        ex.Code.ShouldBe("tenant.cycle");
        await _repository.DidNotReceive().CommitMoveAsync();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static IReadOnlyList<TenantId> Chain(params TenantId[] ids) => ids;
}
