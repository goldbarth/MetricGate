using Microsoft.Extensions.DependencyInjection;
using Plans.Application.Tenants;
using Plans.Contracts.Tenants;
using Plans.Domain.Exceptions;
using Shouldly;
using Tests.Plans.Integration.Infrastructure;

namespace Tests.Plans.Integration.Hierarchy;

[Collection("Plans Integration")]
public sealed class TenantHierarchyIntegrationTests(PlansWebApplicationFactory factory)
{
    private TenantService CreateSut() =>
        factory.Services.CreateScope().ServiceProvider.GetRequiredService<TenantService>();

    // ── Depth: valid insertions ───────────────────────────────────────────────

    [Fact]
    public async Task CreateTenant_Root_Succeeds()
    {
        var sut = CreateSut();
        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-1", "Root", null));
        root.Id.ShouldNotBe(Guid.Empty);
        root.Type.ShouldBe("Root");
    }

    [Fact]
    public async Task CreateTenant_AtDepth1_Reseller_Succeeds()
    {
        var sut = CreateSut();
        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-2", "Root", null));
        var reseller = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-2", "Reseller", root.Id));
        reseller.ParentId.ShouldBe(root.Id);
    }

    [Fact]
    public async Task CreateTenant_AtDepth2_SubReseller_Succeeds()
    {
        var sut = CreateSut();
        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-3", "Root", null));
        var reseller = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-3", "Reseller", root.Id));
        var sub = await sut.CreateAsync(new CreateTenantRequest("SubReseller-H-3", "SubReseller", reseller.Id));
        sub.ParentId.ShouldBe(reseller.Id);
    }

    [Fact]
    public async Task CreateTenant_AtDepth3_Customer_Succeeds()
    {
        var sut = CreateSut();
        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-4", "Root", null));
        var reseller = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-4", "Reseller", root.Id));
        var sub = await sut.CreateAsync(new CreateTenantRequest("SubReseller-H-4", "SubReseller", reseller.Id));
        var customer = await sut.CreateAsync(new CreateTenantRequest("Customer-H-4", "Customer", sub.Id));
        customer.ParentId.ShouldBe(sub.Id);
    }

    // ── Depth: limit exceeded ─────────────────────────────────────────────────

    [Fact]
    public async Task CreateTenant_AtDepth4_ThrowsDepthExceeded()
    {
        var sut = CreateSut();
        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-5", "Root", null));
        var reseller = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-5", "Reseller", root.Id));
        var sub = await sut.CreateAsync(new CreateTenantRequest("SubReseller-H-5", "SubReseller", reseller.Id));
        var customer = await sut.CreateAsync(new CreateTenantRequest("Customer-H-5", "Customer", sub.Id));

        var ex = await Should.ThrowAsync<DomainException>(
            () => sut.CreateAsync(new CreateTenantRequest("TooDeep-H-5", "Reseller", customer.Id)));
        ex.Code.ShouldBe("tenant.depth_exceeded");
    }

    // ── Cycle detection ───────────────────────────────────────────────────────

    [Fact]
    public async Task MoveTenant_DirectCycle_ThrowsCycleException()
    {
        var sut = CreateSut();
        var moveSut = factory.Services.CreateScope().ServiceProvider.GetRequiredService<TenantMoveService>();

        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-6", "Root", null));
        var reseller = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-6", "Reseller", root.Id));
        var sub = await sut.CreateAsync(new CreateTenantRequest("Sub-H-6", "SubReseller", reseller.Id));

        // Moving reseller under sub (its own descendant) creates a cycle.
        var ex = await Should.ThrowAsync<DomainException>(
            () => moveSut.MoveAsync(reseller.Id, new MoveTenantRequest(sub.Id)));
        ex.Code.ShouldBe("tenant.cycle");
    }

    // ── Subtree (recursive descendant CTE, #174) ──────────────────────────────

    [Fact]
    public async Task GetSubtree_ReturnsRootAndAllDescendantsOnly()
    {
        var sut = CreateSut();
        var root = await sut.CreateAsync(new CreateTenantRequest("Root-H-7", "Root", null));
        var branch = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-7a", "Reseller", root.Id));
        var sibling = await sut.CreateAsync(new CreateTenantRequest("Reseller-H-7b", "Reseller", root.Id));
        var sub = await sut.CreateAsync(new CreateTenantRequest("SubReseller-H-7", "SubReseller", branch.Id));
        var customer = await sut.CreateAsync(new CreateTenantRequest("Customer-H-7", "Customer", sub.Id));

        var subtree = await sut.GetSubtreeAsync(branch.Id);

        var ids = subtree.Select(t => t.Id).ToList();
        ids.ShouldBe(new[] { branch.Id, sub.Id, customer.Id }, ignoreOrder: true);
        ids.ShouldNotContain(root.Id);    // ancestor excluded
        ids.ShouldNotContain(sibling.Id); // sibling branch excluded
    }

    [Fact]
    public async Task GetSubtree_NonexistentRoot_ReturnsEmpty()
    {
        var sut = CreateSut();
        var subtree = await sut.GetSubtreeAsync(Guid.NewGuid());
        subtree.ShouldBeEmpty();
    }
}
