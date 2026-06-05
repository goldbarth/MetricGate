using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Plans.Domain.ApiKeys;
using Plans.Domain.Plans;
using Plans.Domain.Tenants;
using Plans.Infrastructure.Persistence;

namespace Plans.Api;

/// <summary>
/// Development-only seed (#190, #182). The realm pins fixed <c>tenant_id</c> values for the seeded admin
/// users (reseller-acme → <c>…0001</c>, customer-beta → <c>…0002</c>) that the create API cannot
/// reproduce (it generates new GUIDs), so a logged-in admin would otherwise see an empty subtree. This
/// seeds <c>Root → Acme (Reseller) → Beta (Customer)</c> with exactly those GUIDs, plus a demo plan
/// assigned to Beta and a demo API key (#182) so the check-path demo widget works out of the box.
/// Idempotent per step and gated to Development by the caller — never runs in production (the demo key
/// is a known, dev-only credential and must never reach a real deployment).
/// </summary>
internal static class DevDataSeeder
{
    // Fixed GUIDs matching the Keycloak realm's tenant_id attributes (infra/keycloak/realm-export.json).
    private static readonly Guid RootId = Guid.Parse("00000000-0000-0000-0000-000000000000");
    private static readonly Guid AcmeId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid BetaId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    // Fixed GUIDs for the demo plan / assignment / API key (#182).
    private static readonly Guid DemoPlanId = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid DemoAssignmentId = Guid.Parse("00000000-0000-0000-0000-0000000000d2");
    private static readonly Guid DemoApiKeyId = Guid.Parse("00000000-0000-0000-0000-0000000000d3");

    /// <summary>
    /// The plaintext demo API key the check-path widget sends in <c>X-Api-Key</c> (#182). Only its SHA-256
    /// hash is stored, exactly as <c>ApiKeyService</c> hashes real keys, so the Enforcement check API
    /// resolves it like any other key. Documented in the README; dev-only.
    /// </summary>
    public const string DemoApiKeyPlaintext = "demo-metricgate-key";

    public static async Task EnsureSeededAsync(PlansDbContext db, CancellationToken ct = default)
    {
        await SeedHierarchyAsync(db, ct);
        await SeedDemoApiKeyAsync(db, ct);
    }

    private static async Task SeedHierarchyAsync(PlansDbContext db, CancellationToken ct)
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

    // Seeds the demo plan, a current assignment to Beta, and the demo API key (#182) so a fresh stack
    // answers /check for the widget. Guarded independently of the hierarchy so it still seeds on a DB
    // that already has the tenants from an earlier run. Beta is guaranteed present by SeedHierarchyAsync.
    private static async Task SeedDemoApiKeyAsync(PlansDbContext db, CancellationToken ct)
    {
        var planId = new PlanId(DemoPlanId);
        if (await db.Plans.AnyAsync(p => p.Id == planId, ct))
            return;

        var now = DateTimeOffset.UtcNow;

        // Demo plan owned by Acme, with generous limits so the demo /check calls are allowed.
        db.Plans.Add(new Plan(planId, new TenantId(AcmeId), "Demo Plan", 100_000, 100, 10m));

        // Current assignment (ValidUntil null) so Beta resolves to the demo plan.
        db.TenantPlanAssignments.Add(
            new TenantPlanAssignment(new TenantPlanAssignmentId(DemoAssignmentId), new TenantId(BetaId), planId, now));

        // Demo API key for Beta: store only the SHA-256 hash of the plaintext, like ApiKeyService does.
        db.ApiKeys.Add(new ApiKey(
            new ApiKeyId(DemoApiKeyId),
            new TenantId(BetaId),
            ComputeHash(DemoApiKeyPlaintext),
            ["check"],
            now,
            expiresAt: null));

        await db.SaveChangesAsync(ct);
    }

    private static string ComputeHash(string plaintext) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plaintext)));
}
