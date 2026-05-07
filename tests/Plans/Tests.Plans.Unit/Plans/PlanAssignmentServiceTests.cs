using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Plans.Application.Plans;
using Plans.Contracts.Plans;
using Plans.Domain.Exceptions;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Plans;

public sealed class PlanAssignmentServiceTests
{
    private readonly ITenantRepository _tenantRepository = Substitute.For<ITenantRepository>();
    private readonly IPlanRepository _planRepository = Substitute.For<IPlanRepository>();
    private readonly ITenantPlanAssignmentRepository _assignmentRepository = Substitute.For<ITenantPlanAssignmentRepository>();
    private readonly PlanAssignmentService _sut;

    public PlanAssignmentServiceTests()
    {
        _sut = new PlanAssignmentService(
            _tenantRepository,
            _planRepository,
            _assignmentRepository,
            NullLogger<PlanAssignmentService>.Instance);
    }

    // ── Not found ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Assign_TenantNotFound_Throws()
    {
        _tenantRepository.FindAsync(Arg.Any<TenantId>()).Returns((Tenant?)null);

        await Should.ThrowAsync<NotFoundException>(() =>
            _sut.AssignAsync(Guid.NewGuid(), new AssignPlanRequest(Guid.NewGuid())));
    }

    [Fact]
    public async Task Assign_PlanNotFound_Throws()
    {
        var tenant = RootTenant();
        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(Arg.Any<PlanId>()).Returns((Plan?)null);

        await Should.ThrowAsync<NotFoundException>(() =>
            _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(Guid.NewGuid())));
    }

    // ── Root tenant (no parent) ───────────────────────────────────────────────

    [Fact]
    public async Task Assign_RootTenant_NoCeilingCheck_Succeeds()
    {
        var tenant = RootTenant();
        var plan = MakePlan(quota: 1000, capacity: 100, refill: 1.0m);

        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(plan.Id).Returns(plan);
        _assignmentRepository.GetCurrentAssignmentAsync(tenant.Id).Returns((TenantPlanAssignment?)null);

        var response = await _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(plan.Id.Value));

        response.Warning.ShouldBeNull();
        response.PlanId.ShouldBe(plan.Id.Value);
        await _assignmentRepository.Received(1).SaveChangesAsync();
    }

    // ── Ceiling violation ─────────────────────────────────────────────────────

    [Fact]
    public async Task Assign_ExceedsCeiling_Throws()
    {
        var parentId = TenantId.New();
        var tenant = ChildTenant(parentId);
        var plan = MakePlan(quota: 9999, capacity: 100, refill: 1.0m);
        var parentPlan = MakePlan(quota: 1000, capacity: 100, refill: 1.0m);
        var parentAssignment = ActiveAssignment(parentId, parentPlan.Id);

        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(plan.Id).Returns(plan);
        _planRepository.FindAsync(parentPlan.Id).Returns(parentPlan);
        _assignmentRepository.GetCurrentAssignmentAsync(tenant.Id).Returns((TenantPlanAssignment?)null);
        _assignmentRepository.GetCurrentAssignmentAsync(parentId).Returns(parentAssignment);

        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(plan.Id.Value)));

        ex.Code.ShouldBe("plan.exceeds_parent_limit");
        await _assignmentRepository.DidNotReceive().SaveChangesAsync();
    }

    // ── Within ceiling, no overbooking ────────────────────────────────────────

    [Fact]
    public async Task Assign_WithinCeiling_NoOverbooking_NoWarning()
    {
        var parentId = TenantId.New();
        var tenant = ChildTenant(parentId);
        var plan = MakePlan(quota: 500, capacity: 50, refill: 0.5m);
        var parentPlan = MakePlan(quota: 1000, capacity: 100, refill: 1.0m);
        var parentAssignment = ActiveAssignment(parentId, parentPlan.Id);

        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(plan.Id).Returns(plan);
        _planRepository.FindAsync(parentPlan.Id).Returns(parentPlan);
        _assignmentRepository.GetCurrentAssignmentAsync(tenant.Id).Returns((TenantPlanAssignment?)null);
        _assignmentRepository.GetCurrentAssignmentAsync(parentId).Returns(parentAssignment);
        _assignmentRepository.GetSiblingCurrentPlansAsync(parentId, tenant.Id).Returns([]);

        var response = await _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(plan.Id.Value));

        response.Warning.ShouldBeNull();
        await _assignmentRepository.Received(1).SaveChangesAsync();
    }

    // ── Aggregate overbooking ─────────────────────────────────────────────────

    [Fact]
    public async Task Assign_AggregateOverbooking_SucceedsWithWarning()
    {
        var parentId = TenantId.New();
        var tenant = ChildTenant(parentId);
        var plan = MakePlan(quota: 600, capacity: 50, refill: 0.5m);
        var parentPlan = MakePlan(quota: 1000, capacity: 100, refill: 1.0m);
        var parentAssignment = ActiveAssignment(parentId, parentPlan.Id);
        // Sibling already uses 500 quota → 500 + 600 = 1100 > 1000
        var siblingPlan = MakePlan(quota: 500, capacity: 30, refill: 0.3m);

        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(plan.Id).Returns(plan);
        _planRepository.FindAsync(parentPlan.Id).Returns(parentPlan);
        _assignmentRepository.GetCurrentAssignmentAsync(tenant.Id).Returns((TenantPlanAssignment?)null);
        _assignmentRepository.GetCurrentAssignmentAsync(parentId).Returns(parentAssignment);
        _assignmentRepository.GetSiblingCurrentPlansAsync(parentId, tenant.Id).Returns([siblingPlan]);

        var response = await _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(plan.Id.Value));

        response.Warning.ShouldNotBeNull();
        response.Warning.ShouldContain("overbooking");
        await _assignmentRepository.Received(1).SaveChangesAsync();
    }

    // ── Closes existing assignment ────────────────────────────────────────────

    [Fact]
    public async Task Assign_ClosesExistingAssignment()
    {
        var tenant = RootTenant();
        var plan = MakePlan(quota: 1000, capacity: 100, refill: 1.0m);
        var existing = ActiveAssignment(tenant.Id, PlanId.New());

        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(plan.Id).Returns(plan);
        _assignmentRepository.GetCurrentAssignmentAsync(tenant.Id).Returns(existing);

        await _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(plan.Id.Value));

        existing.ValidUntil.ShouldNotBeNull();
        await _assignmentRepository.Received(1).SaveChangesAsync();
    }

    // ── Parent has no active plan ─────────────────────────────────────────────

    [Fact]
    public async Task Assign_ParentHasNoActivePlan_SkipsCeilingCheck_Succeeds()
    {
        var parentId = TenantId.New();
        var tenant = ChildTenant(parentId);
        var plan = MakePlan(quota: 9999, capacity: 9999, refill: 99.9m);

        _tenantRepository.FindAsync(tenant.Id).Returns(tenant);
        _planRepository.FindAsync(plan.Id).Returns(plan);
        _assignmentRepository.GetCurrentAssignmentAsync(tenant.Id).Returns((TenantPlanAssignment?)null);
        _assignmentRepository.GetCurrentAssignmentAsync(parentId).Returns((TenantPlanAssignment?)null);

        var response = await _sut.AssignAsync(tenant.Id.Value, new AssignPlanRequest(plan.Id.Value));

        response.Warning.ShouldBeNull();
        await _assignmentRepository.Received(1).SaveChangesAsync();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static Tenant RootTenant()
    {
        var id = TenantId.New();
        return new Tenant(id, TenantType.Root, "Root", DateTimeOffset.UtcNow);
    }

    private static Tenant ChildTenant(TenantId parentId)
    {
        var id = TenantId.New();
        return new Tenant(id, TenantType.Reseller, "Child", DateTimeOffset.UtcNow, parentId);
    }

    private static Plan MakePlan(int quota, int capacity, decimal refill)
        => new(PlanId.New(), TenantId.New(), "Plan", quota, capacity, refill);

    private static TenantPlanAssignment ActiveAssignment(TenantId tenantId, PlanId planId)
        => new(TenantPlanAssignmentId.New(), tenantId, planId, DateTimeOffset.UtcNow.AddHours(-1));
}
