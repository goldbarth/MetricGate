using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Plans.Api;
using Plans.Domain.Tenants;
using Plans.Infrastructure.Persistence;
using Shouldly;

namespace Tests.Plans.Integration.Infrastructure;

// Verifies the Development-only dev seed (#190) against a real migrated schema (Testcontainers): it
// creates the realm-aligned hierarchy with the fixed GUIDs the create API cannot reproduce, and is
// idempotent so repeated startups never duplicate or throw. The fixed seed GUIDs are unique to the
// seeder, so this is safe to run against the shared collection database.
[Collection("Plans Integration")]
public sealed class DevDataSeederIntegrationTests(PlansWebApplicationFactory factory)
{
    private static readonly TenantId RootId = new(Guid.Parse("00000000-0000-0000-0000-000000000000"));
    private static readonly TenantId AcmeId = new(Guid.Parse("00000000-0000-0000-0000-000000000001"));
    private static readonly TenantId BetaId = new(Guid.Parse("00000000-0000-0000-0000-000000000002"));

    private PlansDbContext NewDbContext() =>
        factory.Services.CreateScope().ServiceProvider.GetRequiredService<PlansDbContext>();

    [Fact]
    public async Task Seed_CreatesRealmAlignedHierarchy()
    {
        await DevDataSeeder.EnsureSeededAsync(NewDbContext());

        var db = NewDbContext();
        var root = await db.Tenants.SingleAsync(t => t.Id == RootId);
        var acme = await db.Tenants.SingleAsync(t => t.Id == AcmeId);
        var beta = await db.Tenants.SingleAsync(t => t.Id == BetaId);

        root.Type.ShouldBe(TenantType.Root);
        root.ParentId.ShouldBeNull();

        acme.Type.ShouldBe(TenantType.Reseller);
        acme.ParentId.ShouldBe(RootId);

        beta.Type.ShouldBe(TenantType.Customer);
        beta.ParentId.ShouldBe(AcmeId);
    }

    [Fact]
    public async Task Seed_IsIdempotent_NoDuplicatesOnRepeatedRuns()
    {
        await DevDataSeeder.EnsureSeededAsync(NewDbContext());
        await DevDataSeeder.EnsureSeededAsync(NewDbContext());

        var db = NewDbContext();
        (await db.Tenants.CountAsync(t => t.Id == RootId)).ShouldBe(1);
        (await db.Tenants.CountAsync(t => t.Id == AcmeId)).ShouldBe(1);
        (await db.Tenants.CountAsync(t => t.Id == BetaId)).ShouldBe(1);
    }
}
