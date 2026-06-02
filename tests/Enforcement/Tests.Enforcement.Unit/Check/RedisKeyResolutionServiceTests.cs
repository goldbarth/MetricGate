using Enforcement.Application.Check;
using Enforcement.Domain.Check;
using Enforcement.Infrastructure.Check;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using StackExchange.Redis;

namespace Tests.Enforcement.Unit.Check;

/// <summary>
/// Failure-mode coverage for #55: "Redis down → Enforcement degrades to direct Plans calls."
/// When the cache read throws a <see cref="RedisException"/> the resolver must still answer
/// from Plans (uncached) rather than propagating the failure.
/// </summary>
public sealed class RedisKeyResolutionServiceTests
{
    private const string Hash = "deadbeef";

    private readonly IConnectionMultiplexer _redis = Substitute.For<IConnectionMultiplexer>();
    private readonly IDatabase _db = Substitute.For<IDatabase>();
    private readonly IPlansClient _plans = Substitute.For<IPlansClient>();
    private readonly RedisKeyResolutionService _sut;

    public RedisKeyResolutionServiceTests()
    {
        _redis.GetDatabase().Returns(_db);
        _sut = new RedisKeyResolutionService(_redis, _plans, NullLogger<RedisKeyResolutionService>.Instance);
    }

    private static KeyResolution Resolution() =>
        new(
            ApiKeyId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            PlanId: Guid.NewGuid(),
            PlanName: "demo",
            MonthlyQuota: 1000,
            RateLimitCapacity: 100,
            RefillRatePerSecond: 10,
            IsRevoked: false);

    private void RedisIsDown() =>
        _db.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .ThrowsAsync(new RedisConnectionException(ConnectionFailureType.UnableToConnect, "redis down"));

    // ── Redis down ──

    [Fact]
    public async Task RedisDown_DegradesToDirectPlansCall()
    {
        RedisIsDown();
        var expected = Resolution();
        _plans.ResolveAsync(Hash, Arg.Any<CancellationToken>()).Returns(expected);

        var result = await _sut.ResolveAsync(Hash);

        result.ShouldBe(expected);
        await _plans.Received(1).ResolveAsync(Hash, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RedisDown_AndPlansDown_ReturnsNull()
    {
        RedisIsDown();
        _plans.ResolveAsync(Hash, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("plans down"));

        var result = await _sut.ResolveAsync(Hash);

        result.ShouldBeNull();
    }
}
