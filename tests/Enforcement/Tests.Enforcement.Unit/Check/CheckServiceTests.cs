using Enforcement.Application.Check;
using Enforcement.Application.Events;
using Enforcement.Application.Quota;
using Enforcement.Application.RateLimit;
using Enforcement.Domain.Check;
using Enforcement.Domain.Events;
using Enforcement.Domain.Quota;
using NSubstitute;
using Shouldly;

namespace Tests.Enforcement.Unit.Check;

public sealed class CheckServiceTests
{
    private readonly IKeyResolutionService _resolver = Substitute.For<IKeyResolutionService>();
    private readonly IRateLimiter _rateLimiter = Substitute.For<IRateLimiter>();
    private readonly IQuotaCounter _quotaCounter = Substitute.For<IQuotaCounter>();
    private readonly IUsageEventPublisher _eventPublisher = Substitute.For<IUsageEventPublisher>();
    private readonly CheckService _sut;

    public CheckServiceTests()
    {
        _rateLimiter
            .IsAllowedAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<double>())
            .Returns(new RateLimitResult(Allowed: true, TokensRemaining: 9));

        _sut = new CheckService(_resolver, _rateLimiter, _quotaCounter, _eventPublisher);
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

    // ── Rate Limit ──

    [Fact]
    public async Task CheckAsync_RateLimited_ReturnsDeniedWithRateLimitedReason()
    {
        var resolution = BuildResolution();
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _rateLimiter
            .IsAllowedAsync(resolution.TenantId, resolution.RateLimitCapacity, resolution.RefillRatePerSecond)
            .Returns(new RateLimitResult(Allowed: false, TokensRemaining: 0));

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeFalse();
        result.Reason.ShouldBe(DenyReason.RateLimited);
    }

    [Fact]
    public async Task CheckAsync_RateLimited_DoesNotIncrementQuotaCounter()
    {
        var resolution = BuildResolution();
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _rateLimiter
            .IsAllowedAsync(resolution.TenantId, resolution.RateLimitCapacity, resolution.RefillRatePerSecond)
            .Returns(new RateLimitResult(Allowed: false, TokensRemaining: 0));

        await _sut.CheckAsync("any-key");

        await _quotaCounter.DidNotReceive().IncrementAsync(Arg.Any<Guid>(), Arg.Any<QuotaPeriod>());
    }

    [Fact]
    public async Task CheckAsync_RateLimited_PublishesEvent()
    {
        var resolution = BuildResolution();
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _rateLimiter
            .IsAllowedAsync(resolution.TenantId, resolution.RateLimitCapacity, resolution.RefillRatePerSecond)
            .Returns(new RateLimitResult(Allowed: false, TokensRemaining: 0));

        await _sut.CheckAsync("any-key");

        await _eventPublisher.Received(1).PublishAsync(
            Arg.Is<UsageEvent>(e => !e.Allowed && e.DenyReason == DenyReason.RateLimited));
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
    public async Task CheckAsync_QuotaExceeded_PublishesEvent()
    {
        var resolution = BuildResolution(monthlyQuota: 100);
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly).Returns(101L);

        await _sut.CheckAsync("any-key");

        await _eventPublisher.Received(1).PublishAsync(
            Arg.Is<UsageEvent>(e => !e.Allowed && e.DenyReason == DenyReason.QuotaExceeded));
    }

    [Fact]
    public async Task CheckAsync_RevokedKey_DoesNotIncrementCounter()
    {
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(BuildResolution(isRevoked: true));

        await _sut.CheckAsync("any-key");

        await _quotaCounter.DidNotReceive().IncrementAsync(Arg.Any<Guid>(), Arg.Any<QuotaPeriod>());
    }

    // ── Allowed ──

    [Fact]
    public async Task CheckAsync_Allowed_PublishesEvent()
    {
        var resolution = BuildResolution(monthlyQuota: 100);
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly).Returns(1L);

        await _sut.CheckAsync("any-key");

        await _eventPublisher.Received(1).PublishAsync(
            Arg.Is<UsageEvent>(e => e.Allowed && e.DenyReason == null));
    }

    [Fact]
    public async Task CheckAsync_Allowed_ReturnsCounterStateWithRemainingBudget()
    {
        var resolution = BuildResolution(monthlyQuota: 100);
        _resolver.ResolveAsync(Arg.Any<string>()).Returns(resolution);
        _rateLimiter
            .IsAllowedAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<double>())
            .Returns(new RateLimitResult(Allowed: true, TokensRemaining: 7.5));
        _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly).Returns(40L);

        var result = await _sut.CheckAsync("any-key");

        result.IsAllowed.ShouldBeTrue();
        result.Counters.ShouldNotBeNull();
        result.Counters!.RateLimitTokensRemaining.ShouldBe(7.5);
        result.Counters.QuotaRemaining.ShouldBe(60L);
    }

    [Fact]
    public async Task CheckAsync_Denied_HasNoCounterState()
    {
        _resolver.ResolveAsync(Arg.Any<string>()).Returns((KeyResolution?)null);

        var result = await _sut.CheckAsync("any-key");

        result.Counters.ShouldBeNull();
    }

    // ── Helpers ──

    private static KeyResolution BuildResolution(long monthlyQuota = 1000, bool isRevoked = false) =>
        new(
            ApiKeyId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            PlanId: Guid.NewGuid(),
            PlanName: "Test",
            MonthlyQuota: monthlyQuota,
            RateLimitCapacity: 10,
            RefillRatePerSecond: 1.0,
            IsRevoked: isRevoked);
}
