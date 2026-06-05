using NSubstitute;
using Plans.Application.Plans;
using Plans.Application.Resolution;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Plans;

public sealed class EffectivePlanServiceTests
{
    private readonly ITenantRepository _tenantRepository = Substitute.For<ITenantRepository>();
    private readonly ITenantPlanAssignmentRepository _assignmentRepository = Substitute.For<ITenantPlanAssignmentRepository>();
    private readonly IPlanRepository _planRepository = Substitute.For<IPlanRepository>();
    private readonly EffectivePlanService _sut;

    public EffectivePlanServiceTests()
    {
        // Compose the real resolver so the service is tested over the same effective-plan definition
        // the Enforcement path uses, not a stand-in.
        var resolver = new TenantEffectivePlanResolver(_assignmentRepository, _planRepository);
        _sut = new EffectivePlanService(_tenantRepository, resolver);
    }

    // A subtree where the parent has a plan and the child does not. The child's entry must be null —
    // NOT the parent's plan — proving the view shows each tenant's own assignment only, with no
    // inheritance up the ancestor chain.
    [Fact]
    public async Task GetSubtree_ResolvesOwnPlans_UnassignedChildHasNoEffectivePlan()
    {
        var parent = new Tenant(TenantId.New(), TenantType.Reseller, "Parent", DateTimeOffset.UtcNow);
        var child = new Tenant(TenantId.New(), TenantType.Customer, "Child", DateTimeOffset.UtcNow, parent.Id);
        var parentPlan = new Plan(PlanId.New(), parent.Id, "Platinum", 1000, 100, 2m);
        var parentAssignment = new TenantPlanAssignment(
            TenantPlanAssignmentId.New(), parent.Id, parentPlan.Id, DateTimeOffset.UtcNow);

        _tenantRepository.GetSubtreeAsync(parent.Id).Returns([parent, child]);
        _assignmentRepository.GetCurrentAssignmentAsync(parent.Id).Returns(parentAssignment);
        _planRepository.FindAsync(parentPlan.Id).Returns(parentPlan);
        _assignmentRepository.GetCurrentAssignmentAsync(child.Id).Returns((TenantPlanAssignment?)null);

        var result = await _sut.GetSubtreeAsync(parent.Id.Value);

        result.Count.ShouldBe(2);

        var parentEntry = result.Single(e => e.TenantId == parent.Id.Value);
        parentEntry.Plan.ShouldNotBeNull();
        parentEntry.Plan!.Name.ShouldBe("Platinum");
        parentEntry.Plan.MonthlyQuota.ShouldBe(1000);

        var childEntry = result.Single(e => e.TenantId == child.Id.Value);
        childEntry.Plan.ShouldBeNull();
    }
}
