namespace Plans.Api.Auth;

internal static class Policies
{
    internal const string RootAdminOnly = "RootAdminOnly";
    internal const string ResellerOrAbove = "ResellerOrAbove";
    internal const string TenantAdmin = "TenantAdmin";

    /// <summary>Service-to-service calls authenticated with the internal HS256 token.</summary>
    internal const string Internal = "Internal";
}

internal static class AuthSchemes
{
    /// <summary>JWT bearer scheme validating the shared internal service token.</summary>
    internal const string Internal = "Internal";
}
