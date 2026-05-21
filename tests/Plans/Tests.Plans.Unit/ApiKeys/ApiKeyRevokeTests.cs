using Microsoft.Extensions.Options;
using NSubstitute;
using Plans.Application.ApiKeys;
using Plans.Domain.ApiKeys;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.ApiKeys;

public sealed class ApiKeyRevokeTests
{
    private readonly IApiKeyRepository _apiKeyRepository = Substitute.For<IApiKeyRepository>();
    private readonly ITenantRepository _tenantRepository = Substitute.For<ITenantRepository>();
    private readonly IOutboxRepository _outboxRepository = Substitute.For<IOutboxRepository>();
    private readonly ApiKeyService _sut;

    private static readonly TenantId TenantId = new(Guid.NewGuid());

    public ApiKeyRevokeTests()
    {
        var options = Options.Create(new KeyRotationOptions { GracePeriod = TimeSpan.FromHours(24) });
        _sut = new ApiKeyService(_apiKeyRepository, _tenantRepository, _outboxRepository, options);
    }

    // ── Revoke: success ──────────────────────────────────────────────────────

    [Fact]
    public async Task RevokeAsync_SetsRevokedAt()
    {
        var key = BuildActiveKey();
        _apiKeyRepository.FindByIdAsync(key.Id).Returns(key);

        await _sut.RevokeAsync(key.Id);

        key.RevokedAt.ShouldNotBeNull();
        key.IsActive(DateTimeOffset.UtcNow).ShouldBeFalse();
    }

    [Fact]
    public async Task RevokeAsync_AddsOutboxEntry()
    {
        var key = BuildActiveKey();
        _apiKeyRepository.FindByIdAsync(key.Id).Returns(key);

        await _sut.RevokeAsync(key.Id);

        await _outboxRepository.Received(1).AddAsync(
            Arg.Is<OutboxEntry>(e => e.EventType == "ApiKeyRevokedEvent"),
            Arg.Any<CancellationToken>());
    }

    // ── Revoke: idempotent ───────────────────────────────────────────────────

    [Fact]
    public async Task RevokeAsync_AlreadyRevoked_IsIdempotent()
    {
        var key = BuildActiveKey();
        key.Revoke(DateTimeOffset.UtcNow.AddMinutes(-10));
        _apiKeyRepository.FindByIdAsync(key.Id).Returns(key);

        await Should.NotThrowAsync(() => _sut.RevokeAsync(key.Id));
    }

    // ── Revoke: grace period — both keys ────────────────────────────────────

    [Fact]
    public async Task RevokeAsync_DuringGracePeriod_RevokesSuccessorToo()
    {
        var oldKey = BuildActiveKey();
        var successorKey = BuildActiveKey();
        oldKey.Rotate(successorKey.Id, DateTimeOffset.UtcNow, TimeSpan.FromHours(24));

        _apiKeyRepository.FindByIdAsync(oldKey.Id).Returns(oldKey);
        _apiKeyRepository.FindByIdAsync(successorKey.Id).Returns(successorKey);

        await _sut.RevokeAsync(oldKey.Id);

        oldKey.IsActive(DateTimeOffset.UtcNow).ShouldBeFalse();
        successorKey.IsActive(DateTimeOffset.UtcNow).ShouldBeFalse();
    }

    [Fact]
    public async Task RevokeAsync_DuringGracePeriod_AddsOutboxEntryForBothKeys()
    {
        var oldKey = BuildActiveKey();
        var successorKey = BuildActiveKey();
        oldKey.Rotate(successorKey.Id, DateTimeOffset.UtcNow, TimeSpan.FromHours(24));

        _apiKeyRepository.FindByIdAsync(oldKey.Id).Returns(oldKey);
        _apiKeyRepository.FindByIdAsync(successorKey.Id).Returns(successorKey);

        await _sut.RevokeAsync(oldKey.Id);

        await _outboxRepository.Received(2).AddAsync(
            Arg.Is<OutboxEntry>(e => e.EventType == "ApiKeyRevokedEvent"),
            Arg.Any<CancellationToken>());
    }

    // ── Revoke: not found ────────────────────────────────────────────────────

    [Fact]
    public async Task RevokeAsync_UnknownKey_ThrowsNotFoundException()
    {
        var unknownId = ApiKeyId.New();
        _apiKeyRepository.FindByIdAsync(unknownId).Returns((ApiKey?)null);

        await Should.ThrowAsync<NotFoundException>(() => _sut.RevokeAsync(unknownId));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static ApiKey BuildActiveKey() =>
        new(ApiKeyId.New(), TenantId, "hash", ["check"], DateTimeOffset.UtcNow);
}
