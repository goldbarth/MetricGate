using NSubstitute;
using Plans.Application.Resolution;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Resolution;

public sealed class TenantEffectivePlanResolverTests
{
    private readonly ITenantPlanAssignmentRepository _assignmentRepository = Substitute.For<ITenantPlanAssignmentRepository>();
    private readonly IPlanRepository _planRepository = Substitute.For<IPlanRepository>();
    private readonly TenantEffectivePlanResolver _sut;

    public TenantEffectivePlanResolverTests()
    {
        _sut = new TenantEffectivePlanResolver(_assignmentRepository, _planRepository);
    }

    [Fact]
    public async Task Resolve_OwnCurrentAssignment_ReturnsItsPlan()
    {
        var tenantId = TenantId.New();
        var plan = MakePlan();
        var assignment = new TenantPlanAssignment(TenantPlanAssignmentId.New(), tenantId, plan.Id, DateTimeOffset.UtcNow);
        _assignmentRepository.GetCurrentAssignmentAsync(tenantId).Returns(assignment);
        _planRepository.FindAsync(plan.Id).Returns(plan);

        var result = await _sut.ResolveAsync(tenantId);

        result.ShouldBe(plan);
    }

    // The anti-drift invariant: no ancestor walk. A tenant with no assignment has no effective plan —
    // even if an ancestor has one — exactly as the Enforcement-facing resolution sees it. The plan
    // lookup is never reached, so the resolver can never surface an ancestor's plan.
    [Fact]
    public async Task Resolve_NoAssignment_ReturnsNull_WithoutLookingUpAPlan()
    {
        var tenantId = TenantId.New();
        _assignmentRepository.GetCurrentAssignmentAsync(tenantId).Returns((TenantPlanAssignment?)null);

        var result = await _sut.ResolveAsync(tenantId);

        result.ShouldBeNull();
        await _planRepository.DidNotReceive().FindAsync(Arg.Any<PlanId>());
    }

    [Fact]
    public async Task Resolve_AssignmentButPlanMissing_ReturnsNull()
    {
        var tenantId = TenantId.New();
        var planId = PlanId.New();
        var assignment = new TenantPlanAssignment(TenantPlanAssignmentId.New(), tenantId, planId, DateTimeOffset.UtcNow);
        _assignmentRepository.GetCurrentAssignmentAsync(tenantId).Returns(assignment);
        _planRepository.FindAsync(planId).Returns((Plan?)null);

        var result = await _sut.ResolveAsync(tenantId);

        result.ShouldBeNull();
    }

    private static Plan MakePlan() => new(PlanId.New(), TenantId.New(), "Plan", 1000, 100, 1.0m);
}
