namespace Plans.Api.Auth;

internal static class Policies
{
    internal const string RootAdminOnly = "RootAdminOnly";
    internal const string ResellerOrAbove = "ResellerOrAbove";
    internal const string TenantAdmin = "TenantAdmin";
}
