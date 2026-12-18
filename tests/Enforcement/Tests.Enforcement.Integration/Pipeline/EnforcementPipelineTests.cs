using Enforcement.Application.Check;
using Enforcement.Application.Events;
using Enforcement.Domain.Check;
using Enforcement.Domain.Quota;
using Enforcement.Infrastructure.Events;
using Enforcement.Infrastructure.Quota;
using Enforcement.Infrastructure.RateLimit;
using Shouldly;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Tests.Enforcement.Integration.Pipeline;

public sealed class EnforcementPipelineTests : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();
    private IConnectionMultiplexer _redis = null!;
    private RedisRateLimiter _rateLimiter = null!;
    private RedisQuotaCounter _quotaCounter = null!;
    private IUsageEventPublisher _eventPublisher = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _redis = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
        _rateLimiter = new RedisRateLimiter(_redis);
        _quotaCounter = new RedisQuotaCounter(_redis);
        _eventPublisher = new NoopUsageEventPublisher();
    }

    public async ValueTask DisposeAsync()
    {
        _redis.Dispose();
        await _container.DisposeAsync();
    }

    // ── Rate-limit deny path ──

    [Fact]
    public async Task CheckAsync_RateLimited_ReturnsDeniedRateLimited()
    {
        var resolution = BuildResolution(capacity: 1, refillRate: 0, monthlyQuota: 1000);
        var sut = BuildSut(resolution);

        await sut.CheckAsync("key");
        var result = await sut.CheckAsync("key");

        result.IsAllowed.ShouldBeFalse();
        result.Reason.ShouldBe(DenyReason.RateLimited);
    }

    [Fact]
    public async Task CheckAsync_RateLimited_DoesNotIncrementQuotaCounter()
    {
        var resolution = BuildResolution(capacity: 1, refillRate: 0, monthlyQuota: 1000);
        var sut = BuildSut(resolution);

        await sut.CheckAsync("key");           // allowed — uses the 1 token, counter → 1
        await sut.CheckAsync("key");           // rate-limited — must not touch quota counter

        // Manual increment: if counter is still 1, this returns 2. If rate-limited call
        // incorrectly incremented, this would return 3.
        var count = await _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly);
        count.ShouldBe(2L);
    }

    // ── Quota deny path ──

    [Fact]
    public async Task CheckAsync_QuotaExceeded_ReturnsDeniedQuotaExceeded()
    {
        var resolution = BuildResolution(capacity: 100, refillRate: 0, monthlyQuota: 0);
        var sut = BuildSut(resolution);

        var result = await sut.CheckAsync("key");

        result.IsAllowed.ShouldBeFalse();
        result.Reason.ShouldBe(DenyReason.QuotaExceeded);
    }

    [Fact]
    public async Task CheckAsync_QuotaExceeded_RollsBackCounter()
    {
        var resolution = BuildResolution(capacity: 100, refillRate: 0, monthlyQuota: 0);
        var sut = BuildSut(resolution);

        await sut.CheckAsync("key");           // rate-limit passes, quota denied → DECR

        // Counter must be 0 after rollback. Manual increment returns 1.
        // Without rollback it would return 2.
        var count = await _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly);
        count.ShouldBe(1L);
    }

    // ── Allow path ──

    [Fact]
    public async Task CheckAsync_Allowed_ReturnsAllowed()
    {
        var resolution = BuildResolution(capacity: 10, refillRate: 0, monthlyQuota: 1000);
        var sut = BuildSut(resolution);

        var result = await sut.CheckAsync("key");

        result.IsAllowed.ShouldBeTrue();
    }

    [Fact]
    public async Task CheckAsync_Allowed_IncrementsQuotaCounter()
    {
        var resolution = BuildResolution(capacity: 10, refillRate: 0, monthlyQuota: 1000);
        var sut = BuildSut(resolution);

        await sut.CheckAsync("key");

        var count = await _quotaCounter.IncrementAsync(resolution.TenantId, QuotaPeriod.Monthly);
        count.ShouldBe(2L);
    }

    // ── Helpers ──

    private CheckService BuildSut(KeyResolution resolution) =>
        new(new FakeKeyResolutionService(resolution), _rateLimiter, _quotaCounter, _eventPublisher);

    private static KeyResolution BuildResolution(int capacity, double refillRate, long monthlyQuota) =>
        new(
            ApiKeyId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            PlanId: Guid.NewGuid(),
            PlanName: "Test",
            MonthlyQuota: monthlyQuota,
            RateLimitCapacity: capacity,
            RefillRatePerSecond: refillRate,
            IsRevoked: false);

    private sealed class FakeKeyResolutionService(KeyResolution resolution) : IKeyResolutionService
    {
        public Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default) =>
            Task.FromResult<KeyResolution?>(resolution);
    }
}
