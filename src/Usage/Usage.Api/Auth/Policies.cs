namespace Usage.Api.Auth;

internal static class Policies
{
    /// <summary>Service-to-service calls authenticated with the internal HS256 token.</summary>
    internal const string Internal = "Internal";
}

internal static class AuthSchemes
{
    /// <summary>JWT bearer scheme validating the internal service token.</summary>
    internal const string Internal = "Internal";
}
