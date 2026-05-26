using Enforcement.Application.Check;
using Enforcement.Application.Quota;
using Enforcement.Domain.Check;
using Enforcement.Domain.Quota;
using NSubstitute;
using Shouldly;

namespace Tests.Enforcement.Unit.Check;

public sealed class CheckServiceTests
{
    private readonly IKeyResolutionService _resolver = Substitute.For<IKeyResolutionService>();
    private readonly IQuotaCounter _quotaCounter = Substitute.For<IQuotaCounter>();
    private readonly CheckService _sut;

    public CheckServiceTests()
    {
        _sut = new CheckService(_resolver, _quotaCounter);
    }

    // ── Unknown / Revoked ──

    [Fact]
    public async Task CheckAsync_UnknownKey_ReturnsDeniedWithUnknownKeyReason()
    {
        _resolver.ResolveAsync(Arg.Any<string>()).Returns((KeyResolution?)null);

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeFalse();
        result.Reason.ShouldBe(DenyReason.UnknownKey);
    }

    [Fact]
    public async Task CheckAsync_RevokedKey_ReturnsDeniedWithRevokedKeyReason()
    {
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(BuildResolution(isRevoked: true));

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeFalse();
        result.Reason.ShouldBe(DenyReason.RevokedKey);
    }

    // ── Quota ──

    [Fact]
    public async Task CheckAsync_WithinQuota_ReturnsAllowed()
    {
        var resolution = BuildResolution(monthlyQuota: 100);
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly).Returns(50L);

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeTrue();
        await _quotaCounter.DidNotReceive().DecrementAsync(Arg.Any<Guid>(), Arg.Any<QuotaPeriod>());
    }

    [Fact]
    public async Task CheckAsync_AtExactQuotaLimit_ReturnsAllowed()
    {
        var resolution = BuildResolution(monthlyQuota: 100);
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly).Returns(100L);

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeTrue();
        await _quotaCounter.DidNotReceive().DecrementAsync(Arg.Any<Guid>(), Arg.Any<QuotaPeriod>());
    }

    [Fact]
    public async Task CheckAsync_QuotaExceeded_ReturnsDeniedAndRollsBack()
    {
        var resolution = BuildResolution(monthlyQuota: 100);
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly).Returns(101L);

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeFalse();
        result.Reason.ShouldBe(DenyReason.QuotaExceeded);
        await _quotaCounter.Received(1).DecrementAsync(resolution.TenantId, QuotaPeriod.Monthly);
    }

    [Fact]
    public async Task CheckAsync_RevokedKey_DoesNotIncrementCounter()
    {
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(BuildResolution(isRevoked: true));

        await _sut.CheckAsync("any-key");

        await _quotaCounter.DidNotReceive().IncrementAsync(Arg.Any<Guid>(), Arg.Any<QuotaPeriod>());
    }

    // ── Helpers ──

    private static KeyResolution BuildResolution(long monthlyQuota = 1000, bool isRevoked = false) =>
        new(
            TenantId: Guid.NewGuid(),
            PlanId: Guid.NewGuid(),
            PlanName: "Test",
            MonthlyQuota: monthlyQuota,
            RateLimitCapacity: 10,
            RefillRatePerSecond: 1.0,
            IsRevoked: isRevoked);
}
