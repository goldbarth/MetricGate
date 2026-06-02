using Microsoft.Extensions.DependencyInjection;
using Plans.Application.Plans;
using Plans.Application.Tenants;
using Plans.Contracts.Plans;
using Plans.Contracts.Tenants;
using Plans.Domain.Exceptions;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;
using Shouldly;
using Tests.Plans.Integration.Infrastructure;

namespace Tests.Plans.Integration.Plans;

[Collection("Plans Integration")]
public sealed class PlanAssignmentIntegrationTests(PlansWebApplicationFactory factory)
{
    private T Sut<T>() where T : notnull =>
        factory.Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    // ── Setup helpers ─────────────────────────────────────────────────────────

    private async Task<(Guid rootId, Guid resellerId, Guid customerId)> CreateHierarchyAsync()
    {
        var tenants = Sut<TenantService>();
        var root = await tenants.CreateAsync(new CreateTenantRequest("Root-PA", "Root", null));
        var reseller = await tenants.CreateAsync(new CreateTenantRequest("Reseller-PA", "Reseller", root.Id));
        var customer = await tenants.CreateAsync(new CreateTenantRequest("Customer-PA", "Customer", reseller.Id));
        return (root.Id, reseller.Id, customer.Id);
    }

    private async Task<Guid> CreatePlanAsync(Guid ownerId, int quota, int rateLimit)
    {
        var plans = Sut<PlanService>();
        var plan = await plans.CreateAsync(new CreatePlanRequest(ownerId, $"Plan-{Guid.NewGuid():N}", quota, rateLimit, 10));
        return plan.Id;
    }

    // ── Ceiling: violation rejected ───────────────────────────────────────────

    [Fact]
    public async Task AssignPlan_ExceedsParentCeiling_ThrowsDomainException()
    {
        var (_, resellerId, customerId) = await CreateHierarchyAsync();

        var resellerPlanId = await CreatePlanAsync(resellerId, quota: 1_000, rateLimit: 100);
        var customerPlanId = await CreatePlanAsync(resellerId, quota: 2_000, rateLimit: 100);

        await Sut<PlanAssignmentService>().AssignAsync(resellerId, new AssignPlanRequest(resellerPlanId));

        var ex = await Should.ThrowAsync<DomainException>(
            () => Sut<PlanAssignmentService>().AssignAsync(customerId, new AssignPlanRequest(customerPlanId)));
        ex.Code.ShouldBe("plan.exceeds_parent_limit");
    }

    // ── Aggregate overbooking: succeeds with warning ───────────────────────────

    [Fact]
    public async Task AssignPlan_AggregateOverbooking_SucceedsWithWarning()
    {
        var (_, resellerId, _) = await CreateHierarchyAsync();
        var tenants = Sut<TenantService>();
        var customer1 = await tenants.CreateAsync(new CreateTenantRequest("CustomerOB-1", "Customer", resellerId));
        var customer2 = await tenants.CreateAsync(new CreateTenantRequest("CustomerOB-2", "Customer", resellerId));

        var resellerPlanId = await CreatePlanAsync(resellerId, quota: 1_000, rateLimit: 100);
        var c1PlanId = await CreatePlanAsync(resellerId, quota: 700, rateLimit: 50);
        var c2PlanId = await CreatePlanAsync(resellerId, quota: 700, rateLimit: 50);

        await Sut<PlanAssignmentService>().AssignAsync(resellerId, new AssignPlanRequest(resellerPlanId));
        await Sut<PlanAssignmentService>().AssignAsync(customer1.Id, new AssignPlanRequest(c1PlanId));

        var response = await Sut<PlanAssignmentService>().AssignAsync(customer2.Id, new AssignPlanRequest(c2PlanId));

        response.Warning.ShouldNotBeNullOrEmpty();
    }

    // ── Concurrency: parallel assignment to siblings ──────────────────────────

    [Fact]
    public async Task AssignPlan_ConcurrentSiblings_BothSucceedAndPersist()
    {
        // Two siblings assigned in parallel. Each plan is within the parent ceiling on its own,
        // but together they overbook the parent. Overbooking is allowed (warning, not rejection),
        // so neither assignment may fail and both must persist regardless of interleaving.
        var (_, resellerId, _) = await CreateHierarchyAsync();
        var tenants = Sut<TenantService>();
        var customer1 = await tenants.CreateAsync(new CreateTenantRequest("CustomerCC-1", "Customer", resellerId));
        var customer2 = await tenants.CreateAsync(new CreateTenantRequest("CustomerCC-2", "Customer", resellerId));

        var resellerPlanId = await CreatePlanAsync(resellerId, quota: 1_000, rateLimit: 100);
        var c1PlanId = await CreatePlanAsync(resellerId, quota: 700, rateLimit: 50);
        var c2PlanId = await CreatePlanAsync(resellerId, quota: 700, rateLimit: 50);

        await Sut<PlanAssignmentService>().AssignAsync(resellerId, new AssignPlanRequest(resellerPlanId));

        // Each call resolves its own scope (separate DbContext), so the two assignments run
        // concurrently the way two parallel API requests would.
        var assign1 = Sut<PlanAssignmentService>().AssignAsync(customer1.Id, new AssignPlanRequest(c1PlanId));
        var assign2 = Sut<PlanAssignmentService>().AssignAsync(customer2.Id, new AssignPlanRequest(c2PlanId));

        await Should.NotThrowAsync(() => Task.WhenAll(assign1, assign2));

        var assignments = Sut<ITenantPlanAssignmentRepository>();
        var current1 = await assignments.GetCurrentAssignmentAsync(new TenantId(customer1.Id));
        var current2 = await assignments.GetCurrentAssignmentAsync(new TenantId(customer2.Id));

        current1.ShouldNotBeNull();
        current1.PlanId.Value.ShouldBe(c1PlanId);
        current2.ShouldNotBeNull();
        current2.PlanId.Value.ShouldBe(c2PlanId);
    }
}
