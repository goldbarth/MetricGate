using NSubstitute;
using Plans.Application.Tenants;
using Plans.Contracts.Tenants;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Tenants;

public sealed class TenantServiceTests
{
    private readonly ITenantRepository _repository = Substitute.For<ITenantRepository>();
    private readonly IOutboxRepository _outbox = Substitute.For<IOutboxRepository>();
    private readonly TenantService _sut;

    public TenantServiceTests()
    {
        var hierarchyService = new TenantHierarchyService(_repository);
        _sut = new TenantService(_repository, hierarchyService, _outbox);
    }

    // ── CreateAsync ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_Root_WithoutParent_Succeeds()
    {
        var request = new CreateTenantRequest("Acme Root", "Root", null);

        var response = await _sut.CreateAsync(request);

        response.Type.ShouldBe("Root");
        response.Name.ShouldBe("Acme Root");
        response.ParentId.ShouldBeNull();
        await _repository.Received(1).AddAsync(Arg.Any<Tenant>());
    }

    [Fact]
    public async Task Create_Reseller_WithValidParent_Succeeds()
    {
        var parentId = TenantId.New();
        var parent = new Tenant(parentId, TenantType.Root, "Root", DateTimeOffset.UtcNow);
        _repository.FindAsync(parentId).Returns(parent);
        _repository.GetAncestorChainAsync(parentId).Returns(Chain(parentId));

        var request = new CreateTenantRequest("Reseller A", "Reseller", parentId.Value);

        var response = await _sut.CreateAsync(request);

        response.Type.ShouldBe("Reseller");
        response.ParentId.ShouldBe(parentId.Value);
    }

    [Fact]
    public async Task Create_InvalidType_Throws()
    {
        var request = new CreateTenantRequest("X", "UnknownType", null);

        var ex = await Should.ThrowAsync<DomainException>(() => _sut.CreateAsync(request));

        ex.Code.ShouldBe("tenant.invalid_type");
    }

    [Fact]
    public async Task Create_NonRoot_WithoutParent_Throws()
    {
        var request = new CreateTenantRequest("X", "Reseller", null);

        var ex = await Should.ThrowAsync<DomainException>(() => _sut.CreateAsync(request));

        ex.Code.ShouldBe("tenant.parent_required");
    }

    [Fact]
    public async Task Create_ParentNotFound_Throws()
    {
        var missingId = Guid.NewGuid();
        _repository.FindAsync(new TenantId(missingId)).Returns((Tenant?)null);

        var request = new CreateTenantRequest("X", "Reseller", missingId);

        await Should.ThrowAsync<NotFoundException>(() => _sut.CreateAsync(request));
    }

    [Fact]
    public async Task Create_DepthExceeded_Throws()
    {
        var parentId = TenantId.New();
        var parent = new Tenant(parentId, TenantType.SubReseller, "Sub", DateTimeOffset.UtcNow);
        _repository.FindAsync(parentId).Returns(parent);

        // Chain of 4 = parent at depth 3 → new tenant would exceed MaxHierarchyDepth
        _repository.GetAncestorChainAsync(parentId)
            .Returns(Chain(TenantId.New(), TenantId.New(), TenantId.New(), parentId));

        var request = new CreateTenantRequest("X", "Customer", parentId.Value);

        var ex = await Should.ThrowAsync<DomainException>(() => _sut.CreateAsync(request));

        ex.Code.ShouldBe("tenant.depth_exceeded");
    }

    // ── GetAsync ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Get_ExistingTenant_ReturnsResponse()
    {
        var id = TenantId.New();
        var tenant = new Tenant(id, TenantType.Reseller, "Reseller A", DateTimeOffset.UtcNow);
        _repository.FindAsync(id).Returns(tenant);

        var response = await _sut.GetAsync(id.Value);

        response.Id.ShouldBe(id.Value);
        response.Name.ShouldBe("Reseller A");
    }

    [Fact]
    public async Task Get_NotFound_Throws()
    {
        _repository.FindAsync(Arg.Any<TenantId>()).Returns((Tenant?)null);

        await Should.ThrowAsync<NotFoundException>(() => _sut.GetAsync(Guid.NewGuid()));
    }

    // ── ListAsync ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task List_WithoutFilter_ReturnsAll()
    {
        var tenants = new List<Tenant>
        {
            new(TenantId.New(), TenantType.Root, "Root", DateTimeOffset.UtcNow),
            new(TenantId.New(), TenantType.Reseller, "Reseller", DateTimeOffset.UtcNow),
        };
        _repository.ListAsync(null).Returns(tenants);

        var result = await _sut.ListAsync(null);

        result.Count.ShouldBe(2);
    }

    [Fact]
    public async Task List_WithParentFilter_DelegatesToRepository()
    {
        var parentId = Guid.NewGuid();
        _repository.ListAsync(new TenantId(parentId)).Returns([]);

        await _sut.ListAsync(parentId);

        await _repository.Received(1).ListAsync(new TenantId(parentId));
    }

    // ── DeleteAsync ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_NotFound_Throws()
    {
        _repository.FindAsync(Arg.Any<TenantId>()).Returns((Tenant?)null);

        await Should.ThrowAsync<NotFoundException>(() => _sut.DeleteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_HasDescendants_Throws()
    {
        var id = TenantId.New();
        _repository.FindAsync(id).Returns(new Tenant(id, TenantType.Reseller, "R", DateTimeOffset.UtcNow));
        _repository.HasDescendantsAsync(id).Returns(true);

        var ex = await Should.ThrowAsync<DomainException>(() => _sut.DeleteAsync(id.Value));

        ex.Code.ShouldBe("tenant.has_descendants");
    }

    [Fact]
    public async Task Delete_Success_CallsRepository()
    {
        var id = TenantId.New();
        _repository.FindAsync(id).Returns(new Tenant(id, TenantType.Customer, "C", DateTimeOffset.UtcNow));
        _repository.HasDescendantsAsync(id).Returns(false);

        await Should.NotThrowAsync(() => _sut.DeleteAsync(id.Value));

        await _repository.Received(1).DeleteAsync(id);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static IReadOnlyList<TenantId> Chain(params TenantId[] ids) => ids;
}
