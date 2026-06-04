namespace Bff.Auth;

/// <summary>
/// Keycloak realm role names, identical to the Plans service (Plans.Api.Auth.Roles). The BFF is the
/// single enforcement point for admin authorization (ADR-012), so it gates on the same roles Plans
/// guarded its admin endpoints with in V1.
/// </summary>
internal static class Roles
{
    internal const string RootAdmin = "root-admin";
    internal const string ResellerAdmin = "reseller-admin";
    internal const string CustomerAdmin = "customer-admin";

    /// <summary>Roles allowed to act from the reseller tier upward (mirrors Plans' ResellerOrAbove).</summary>
    internal static readonly string[] ResellerOrAbove = [RootAdmin, ResellerAdmin];

    /// <summary>Roles allowed to act as a tenant admin (mirrors Plans' TenantAdmin).</summary>
    internal static readonly string[] TenantAdmin = [RootAdmin, ResellerAdmin, CustomerAdmin];

    /// <summary>Root-admin only (mirrors Plans' RootAdminOnly).</summary>
    internal static readonly string[] RootAdminOnly = [RootAdmin];
}
