namespace Bff.Plans;

/// <summary>
/// Configuration for the BFF → Plans service-to-service edge (#168). The BFF mints a
/// short-lived Internal JWT signed with <see cref="InternalJwtSecret"/> (the key Plans holds
/// for issuer "bff" under its Internal scheme, Internal:Keys:bff, ADR-009/ADR-010) and calls Plans at
/// <see cref="BaseUrl"/>. The secret is supplied via configuration / environment variable
/// in production, never committed.
/// </summary>
public sealed class PlansClientOptions
{
    public const string SectionName = "PlansClient";

    /// <summary>Name of the typed/named <c>HttpClient</c> configured for the Plans edge.</summary>
    public const string HttpClientName = "Plans";

    public string BaseUrl { get; set; } = string.Empty;
    public string InternalJwtSecret { get; set; } = string.Empty;
}
