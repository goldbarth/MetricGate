using Microsoft.EntityFrameworkCore;
using Plans.Domain.Tenants;
using Plans.Infrastructure.Persistence;

namespace Plans.Api;

/// <summary>
/// Development-only seed of a small tenant hierarchy (#190). The realm pins fixed <c>tenant_id</c>
/// values for the seeded admin users (reseller-acme → <c>…0001</c>, customer-beta → <c>…0002</c>) that
/// the create API cannot reproduce (it generates new GUIDs), so a logged-in admin would otherwise see
/// an empty subtree. This seeds <c>Root → Acme (Reseller) → Beta (Customer)</c> with exactly those
/// GUIDs, making the subtree and create flows demonstrable out of the box. Idempotent and gated to
/// Development by the caller — never runs in production.
/// </summary>
internal static class DevDataSeeder
{
    // Fixed GUIDs matching the Keycloak realm's tenant_id attributes (infra/keycloak/realm-export.json).
    private static readonly Guid RootId = Guid.Parse("00000000-0000-0000-0000-000000000000");
    private static readonly Guid AcmeId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid BetaId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    public static async Task EnsureSeededAsync(PlansDbContext db, CancellationToken ct = default)
    {
        var rootId = new TenantId(RootId);

        // Idempotent: if the seeded root already exists, the hierarchy is present — do nothing.
        // The captured id is parameterized through the strongly-typed-id value converter.
        if (await db.Tenants.AnyAsync(t => t.Id == rootId, ct))
            return;

        var now = DateTimeOffset.UtcNow;
        var root = new Tenant(rootId, TenantType.Root, "Root", now);
        var acme = new Tenant(new TenantId(AcmeId), TenantType.Reseller, "Acme", now, rootId);
        var beta = new Tenant(new TenantId(BetaId), TenantType.Customer, "Beta", now, new TenantId(AcmeId));

        db.Tenants.AddRange(root, acme, beta);
        await db.SaveChangesAsync(ct);
    }
}
