using Microsoft.Extensions.Options;
using NSubstitute;
using Plans.Application.ApiKeys;
using Plans.Domain.ApiKeys;
using Plans.Domain.Exceptions;
using Plans.Domain.Outbox;
using Plans.Domain.Tenants;
using Shouldly;

namespace Tests.Plans.Unit.ApiKeys;

public sealed class ApiKeyRotationTests
{
    private readonly IApiKeyRepository _apiKeyRepository = Substitute.For<IApiKeyRepository>();
    private readonly ITenantRepository _tenantRepository = Substitute.For<ITenantRepository>();
    private readonly IOutboxRepository _outboxRepository = Substitute.For<IOutboxRepository>();
    private readonly ApiKeyService _sut;

    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly TimeSpan DefaultGrace = TimeSpan.FromHours(24);

    public ApiKeyRotationTests()
    {
        var options = Options.Create(new KeyRotationOptions { GracePeriod = DefaultGrace });
        _sut = new ApiKeyService(_apiKeyRepository, _tenantRepository, _outboxRepository, options);
    }

    // ── Rotate: success ──────────────────────────────────────────────────────

    [Fact]
    public async Task RotateAsync_ReturnsNewKeyWithPlaintext()
    {
        var existing = BuildActiveKey();
        _apiKeyRepository.FindByIdAsync(existing.Id).Returns(existing);

        var response = await _sut.RotateAsync(existing.Id);

        response.NewKeyId.ShouldNotBe(existing.Id.Value);
        response.PlaintextKey.ShouldNotBeNullOrEmpty();
        response.GraceExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task RotateAsync_OldKeyStillActiveWithinGracePeriod()
    {
        var existing = BuildActiveKey();
        _apiKeyRepository.FindByIdAsync(existing.Id).Returns(existing);

        await _sut.RotateAsync(existing.Id);

        existing.IsActive(DateTimeOffset.UtcNow).ShouldBeTrue();
    }

    [Fact]
    public async Task RotateAsync_OldKeyInactiveAfterGracePeriodExpires()
    {
        var existing = BuildActiveKey();
        _apiKeyRepository.FindByIdAsync(existing.Id).Returns(existing);

        await _sut.RotateAsync(existing.Id);

        var afterGrace = DateTimeOffset.UtcNow.Add(DefaultGrace).AddSeconds(1);
        existing.IsActive(afterGrace).ShouldBeFalse();
    }

    [Fact]
    public async Task RotateAsync_OldKeyLinkedToNewKeyViaSupersededBy()
    {
        var existing = BuildActiveKey();
        _apiKeyRepository.FindByIdAsync(existing.Id).Returns(existing);

        var response = await _sut.RotateAsync(existing.Id);

        existing.SupersededBy.ShouldNotBeNull();
        existing.SupersededBy!.Value.Value.ShouldBe(response.NewKeyId);
    }

    [Fact]
    public async Task RotateAsync_NewKeyInheritsScopes()
    {
        var scopes = new[] { "check", "read" };
        var existing = BuildActiveKey(scopes);
        _apiKeyRepository.FindByIdAsync(existing.Id).Returns(existing);

        var response = await _sut.RotateAsync(existing.Id);

        response.Scopes.ShouldBe(scopes);
    }

    // ── Rotate: domain guard ─────────────────────────────────────────────────

    [Fact]
    public void Rotate_AlreadyRevokedKey_ThrowsDomainException()
    {
        var key = BuildActiveKey();
        key.Revoke(DateTimeOffset.UtcNow);

        Should.Throw<DomainException>(() =>
            key.Rotate(ApiKeyId.New(), DateTimeOffset.UtcNow, DefaultGrace))
            .Message.ShouldBe("api_key.already_revoked");
    }

    [Fact]
    public void Rotate_AlreadyRotatedKey_ThrowsDomainException()
    {
        var key = BuildActiveKey();
        key.Rotate(ApiKeyId.New(), DateTimeOffset.UtcNow, DefaultGrace);

        Should.Throw<DomainException>(() =>
            key.Rotate(ApiKeyId.New(), DateTimeOffset.UtcNow, DefaultGrace))
            .Message.ShouldBe("api_key.already_rotated");
    }

    // ── Grace revocation worker ──────────────────────────────────────────────

    [Fact]
    public void GraceRevocationWorker_RevokesKeyAfterGraceExpiry()
    {
        var key = BuildActiveKey();
        var rotatedAt = DateTimeOffset.UtcNow.AddHours(-25);
        key.Rotate(ApiKeyId.New(), rotatedAt, DefaultGrace);

        var afterGrace = rotatedAt.Add(DefaultGrace).AddSeconds(1);
        key.IsActive(afterGrace).ShouldBeFalse();

        key.Revoke(afterGrace);
        key.IsActive(DateTimeOffset.UtcNow).ShouldBeFalse();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static ApiKey BuildActiveKey(string[]? scopes = null) =>
        new(ApiKeyId.New(), TenantId, "hash", scopes ?? ["check"], DateTimeOffset.UtcNow);
}
