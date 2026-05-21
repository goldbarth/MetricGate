using Microsoft.Extensions.DependencyInjection;
using Plans.Application.ApiKeys;
using Plans.Application.Tenants;
using Plans.Contracts.ApiKeys;
using Plans.Contracts.Tenants;
using Plans.Domain.ApiKeys;
using Plans.Domain.Tenants;
using Shouldly;
using Tests.Plans.Integration.Infrastructure;

namespace Tests.Plans.Integration.ApiKeys;

[Collection("Plans Integration")]
public sealed class ApiKeyRotationIntegrationTests(PlansWebApplicationFactory factory)
{
    private T Sut<T>() where T : notnull =>
        factory.Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    private async Task<Guid> CreateTenantAsync()
    {
        var svc = Sut<TenantService>();
        var root = await svc.CreateAsync(new CreateTenantRequest($"Root-AK-{Guid.NewGuid():N}", "Root", null));
        return root.Id;
    }

    private async Task<(Guid KeyId, string Plaintext)> CreateKeyAsync(Guid tenantId)
    {
        var svc = Sut<ApiKeyService>();
        var resp = await svc.CreateAsync(new TenantId(tenantId), new CreateApiKeyRequest(null, null));
        return (resp.Id, resp.PlaintextKey);
    }

    // ── Rotation: new key returned ────────────────────────────────────────────

    [Fact]
    public async Task RotateAsync_ReturnsNewPlaintextKey()
    {
        var tenantId = await CreateTenantAsync();
        var (keyId, original) = await CreateKeyAsync(tenantId);

        var rotated = await Sut<ApiKeyService>().RotateAsync(new ApiKeyId(keyId));

        rotated.PlaintextKey.ShouldNotBe(original);
        rotated.NewKeyId.ShouldNotBe(keyId);
    }

    // ── Grace period: both keys active ────────────────────────────────────────

    [Fact]
    public async Task RotateAsync_BothKeysActiveWithinGracePeriod()
    {
        var tenantId = await CreateTenantAsync();
        var (keyId, _) = await CreateKeyAsync(tenantId);

        var rotated = await Sut<ApiKeyService>().RotateAsync(new ApiKeyId(keyId));

        var repo = factory.Services.CreateScope().ServiceProvider.GetRequiredService<IApiKeyRepository>();
        var oldKey = await repo.FindByIdAsync(new ApiKeyId(keyId));
        var newKey = await repo.FindByIdAsync(new ApiKeyId(rotated.NewKeyId));

        oldKey!.IsActive(DateTimeOffset.UtcNow).ShouldBeTrue();
        newKey!.IsActive(DateTimeOffset.UtcNow).ShouldBeTrue();
        oldKey.GraceExpiresAt.ShouldNotBeNull();
        rotated.GraceExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
    }

    // ── Post-grace: old key inactive via GraceExpiresAt ───────────────────────

    [Fact]
    public async Task RotateAsync_OldKeyInactiveAfterGraceExpiry()
    {
        var tenantId = await CreateTenantAsync();
        var (keyId, _) = await CreateKeyAsync(tenantId);

        await Sut<ApiKeyService>().RotateAsync(new ApiKeyId(keyId));

        var repo = factory.Services.CreateScope().ServiceProvider.GetRequiredService<IApiKeyRepository>();
        var oldKey = await repo.FindByIdAsync(new ApiKeyId(keyId));

        var afterGrace = oldKey!.GraceExpiresAt!.Value.AddSeconds(1);
        oldKey.IsActive(afterGrace).ShouldBeFalse();
    }

    // ── Revoke during grace: both keys revoked ────────────────────────────────

    [Fact]
    public async Task RevokeAsync_DuringGrace_RevokesOldAndNewKey()
    {
        var tenantId = await CreateTenantAsync();
        var (keyId, _) = await CreateKeyAsync(tenantId);

        var rotated = await Sut<ApiKeyService>().RotateAsync(new ApiKeyId(keyId));
        await Sut<ApiKeyService>().RevokeAsync(new ApiKeyId(keyId));

        var repo = factory.Services.CreateScope().ServiceProvider.GetRequiredService<IApiKeyRepository>();
        var oldKey = await repo.FindByIdAsync(new ApiKeyId(keyId));
        var newKey = await repo.FindByIdAsync(new ApiKeyId(rotated.NewKeyId));

        oldKey!.RevokedAt.ShouldNotBeNull();
        newKey!.RevokedAt.ShouldNotBeNull();
    }
}
