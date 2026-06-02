using NSubstitute;
using Plans.Application.Plans;
using Plans.Contracts.Plans;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.Plans;

public sealed class PlanServiceTests
{
    private readonly IPlanRepository _planRepository = Substitute.For<IPlanRepository>();
    private readonly ITenantRepository _tenantRepository = Substitute.For<ITenantRepository>();
    private readonly IOutboxRepository _outboxRepository = Substitute.For<IOutboxRepository>();
    private readonly PlanService _sut;

    public PlanServiceTests()
    {
        _sut = new PlanService(_planRepository, _tenantRepository, _outboxRepository);
    }

    // ── CreateAsync ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Create_ValidRequest_Succeeds()
    {
        var ownerId = TenantId.New();
        var owner = new Tenant(ownerId, TenantType.Reseller, "R", DateTimeOffset.UtcNow);
        _tenantRepository.FindAsync(ownerId).Returns(owner);

        var request = new CreatePlanRequest(ownerId.Value, "Basic", 1000, 100, 1.5m);
        var response = await _sut.CreateAsync(request);

        response.Name.ShouldBe("Basic");
        response.MonthlyQuota.ShouldBe(1000);
        response.OwnerTenantId.ShouldBe(ownerId.Value);
        await _planRepository.Received(1).AddAsync(Arg.Any<Plan>());
    }

    [Fact]
    public async Task Create_OwnerNotFound_Throws()
    {
        _tenantRepository.FindAsync(Arg.Any<TenantId>()).Returns((Tenant?)null);

        var request = new CreatePlanRequest(Guid.NewGuid(), "Basic", 1000, 100, 1.5m);

        await Should.ThrowAsync<NotFoundException>(() => _sut.CreateAsync(request));
    }

    [Theory]
    [InlineData(0, 100, 1.0, "plan.invalid_quota")]
    [InlineData(-1, 100, 1.0, "plan.invalid_quota")]
    [InlineData(100, 0, 1.0, "plan.invalid_capacity")]
    [InlineData(100, -1, 1.0, "plan.invalid_capacity")]
    [InlineData(100, 100, 0.0, "plan.invalid_refill_rate")]
    [InlineData(100, 100, -1.0, "plan.invalid_refill_rate")]
    public async Task Create_InvalidLimits_Throws(
        int quota, int capacity, double refill, string expectedCode)
    {
        var request = new CreatePlanRequest(Guid.NewGuid(), "X", quota, capacity, (decimal)refill);

        var ex = await Should.ThrowAsync<DomainException>(() => _sut.CreateAsync(request));

        ex.Code.ShouldBe(expectedCode);
        await _tenantRepository.DidNotReceive().FindAsync(Arg.Any<TenantId>());
    }

    // ── GetAsync ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Get_ExistingPlan_ReturnsResponse()
    {
        var planId = PlanId.New();
        var plan = new Plan(planId, TenantId.New(), "Pro", 5000, 200, 2.0m);
        _planRepository.FindAsync(planId).Returns(plan);

        var response = await _sut.GetAsync(planId.Value);

        response.Id.ShouldBe(planId.Value);
        response.Name.ShouldBe("Pro");
    }

    [Fact]
    public async Task Get_NotFound_Throws()
    {
        _planRepository.FindAsync(Arg.Any<PlanId>()).Returns((Plan?)null);

        await Should.ThrowAsync<NotFoundException>(() => _sut.GetAsync(Guid.NewGuid()));
    }

    // ── ListAsync ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task List_WithoutFilter_ReturnsAll()
    {
        var plans = new List<Plan>
        {
            new(PlanId.New(), TenantId.New(), "Basic", 1000, 100, 1.0m),
            new(PlanId.New(), TenantId.New(), "Pro",   5000, 500, 5.0m),
        };
        _planRepository.ListAsync(null).Returns(plans);

        var result = await _sut.ListAsync(null);

        result.Count.ShouldBe(2);
    }

    [Fact]
    public async Task List_WithOwnerFilter_DelegatesToRepository()
    {
        var ownerId = Guid.NewGuid();
        _planRepository.ListAsync(new TenantId(ownerId)).Returns([]);

        await _sut.ListAsync(ownerId);

        await _planRepository.Received(1).ListAsync(new TenantId(ownerId));
    }

    // ── UpdateAsync ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Update_ValidRequest_UpdatesAndSaves()
    {
        var planId = PlanId.New();
        var plan = new Plan(planId, TenantId.New(), "Basic", 1000, 100, 1.0m);
        _planRepository.FindAsync(planId).Returns(plan);

        var response = await _sut.UpdateAsync(planId.Value, new UpdatePlanRequest(9999, 999, 9.9m));

        response.MonthlyQuota.ShouldBe(9999);
        response.RateLimitCapacity.ShouldBe(999);
        response.RefillRatePerSecond.ShouldBe(9.9m);
        await _planRepository.Received(1).SaveChangesAsync();
    }

    [Fact]
    public async Task Update_PlanNotFound_Throws()
    {
        _planRepository.FindAsync(Arg.Any<PlanId>()).Returns((Plan?)null);

        await Should.ThrowAsync<NotFoundException>(() =>
            _sut.UpdateAsync(Guid.NewGuid(), new UpdatePlanRequest(100, 100, 1.0m)));
    }

    [Fact]
    public async Task Update_InvalidLimits_Throws()
    {
        var ex = await Should.ThrowAsync<DomainException>(() =>
            _sut.UpdateAsync(Guid.NewGuid(), new UpdatePlanRequest(0, 100, 1.0m)));

        ex.Code.ShouldBe("plan.invalid_quota");
        await _planRepository.DidNotReceive().FindAsync(Arg.Any<PlanId>());
    }
}
