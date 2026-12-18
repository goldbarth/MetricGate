using Enforcement.Infrastructure.RateLimit;
using Shouldly;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Tests.Enforcement.Integration.RateLimit;

public sealed class TokenBucketTests : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();
    private IConnectionMultiplexer _redis = null!;
    private RedisRateLimiter _sut = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _redis = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
        _sut = new RedisRateLimiter(_redis);
    }

    public async ValueTask DisposeAsync()
    {
        _redis.Dispose();
        await _container.DisposeAsync();
    }

    // ── Allow / Deny ──

    [Fact]
    public async Task IsAllowedAsync_FirstRequest_ReturnsTrue()
    {
        var result = await _sut.IsAllowedAsync(Guid.NewGuid(), capacity: 5, refillRatePerSecond: 1.0);

        result.Allowed.ShouldBeTrue();
    }

    [Fact]
    public async Task IsAllowedAsync_WithinCapacity_AllRequestsAllowed()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 5;

        var results = new bool[capacity];
        for (var i = 0; i < capacity; i++)
            results[i] = (await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0)).Allowed;

        results.ShouldAllBe(r => r);
    }

    [Fact]
    public async Task IsAllowedAsync_BucketExhausted_ReturnsFalse()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 3;

        for (var i = 0; i < capacity; i++)
            await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);

        var result = await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);

        result.Allowed.ShouldBeFalse();
    }

    // ── Refill ──

    [Fact]
    public async Task IsAllowedAsync_AfterRefill_AllowsAgain()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 1;

        // Drain with rate=0 so the denial is deterministic and not affected by
        // the Redis round-trip latency (a non-zero rate can refill a token
        // between the two calls and make the second one pass).
        await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);
        var deniedImmediately = await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);
        deniedImmediately.Allowed.ShouldBeFalse();

        await Task.Delay(TimeSpan.FromMilliseconds(50));

        // A fast rate guarantees ≥1 token is refilled after the 50ms wait.
        var allowedAfterRefill = await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 100.0);
        allowedAfterRefill.Allowed.ShouldBeTrue();
    }

    [Fact]
    public async Task IsAllowedAsync_InitialBucketStartsAtCapacity()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 3;

        var allowed = 0;
        for (var i = 0; i < capacity + 5; i++)
            if ((await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0)).Allowed)
                allowed++;

        allowed.ShouldBe(capacity);
    }

    [Fact]
    public async Task IsAllowedAsync_RefillDoesNotExceedCapacity()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 2;

        // Drain with rate=0 so no mid-loop refill contaminates the count.
        for (var i = 0; i < capacity; i++)
            await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);

        // 100ms at 10 000/s would give 1 000 tokens without the cap — we expect exactly capacity.
        await Task.Delay(TimeSpan.FromMilliseconds(100));

        // First call with high rate triggers the refill calculation; rest use rate=0
        // so the stored token value doesn't change due to elapsed time.
        var allowed = 0;
        for (var i = 0; i < capacity + 5; i++)
        {
            var rate = i == 0 ? 10_000.0 : 0.0;
            if ((await _sut.IsAllowedAsync(tenantId, capacity, rate)).Allowed)
                allowed++;
        }

        allowed.ShouldBe(capacity);
    }

    // ── Concurrency ──

    [Fact]
    public async Task IsAllowedAsync_ConcurrentRequests_ExactlyCapacityAllowed()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 10;
        const int totalRequests = 20;

        var tasks = Enumerable
            .Range(0, totalRequests)
            .Select(_ => _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0));

        var results = await Task.WhenAll(tasks);

        results.Count(r => r.Allowed).ShouldBe(capacity);
        results.Count(r => !r.Allowed).ShouldBe(totalRequests - capacity);
    }

    // ── Tokens Remaining (#183) ──

    [Fact]
    public async Task IsAllowedAsync_ReportsTokensRemainingAfterConsumption()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 5;

        // First request starts the bucket full at capacity, then consumes one token.
        var result = await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);

        result.Allowed.ShouldBeTrue();
        result.TokensRemaining.ShouldBe(capacity - 1);
    }

    [Fact]
    public async Task IsAllowedAsync_DeniedRequest_ReportsTokensBelowOne()
    {
        var tenantId = Guid.NewGuid();
        const int capacity = 2;

        for (var i = 0; i < capacity; i++)
            await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);

        var denied = await _sut.IsAllowedAsync(tenantId, capacity, refillRatePerSecond: 0.0);

        denied.Allowed.ShouldBeFalse();
        denied.TokensRemaining.ShouldBeLessThan(1.0);
    }
}

