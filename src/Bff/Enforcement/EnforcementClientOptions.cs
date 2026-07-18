namespace Bff.Enforcement;

/// <summary>
/// Configuration for the BFF → Enforcement edge used by the demo check widget (#184). Unlike the
/// Plans edge, the Enforcement check API authenticates the caller by API key, not the internal JWT:
/// the BFF holds the dev-only demo key server-side (<see cref="DemoApiKey"/>) and attaches it as the
/// <c>X-Api-Key</c> header, so the key never reaches the browser (src/Bff/CLAUDE.md). The demo key is
/// seeded only in Development; in production <see cref="DemoApiKey"/> is empty and the widget endpoint
/// reports the demo as unavailable rather than forwarding.
/// </summary>
public sealed class EnforcementClientOptions
{
    public const string SectionName = "EnforcementClient";

    /// <summary>Name of the named <c>HttpClient</c> configured for the Enforcement edge.</summary>
    public const string HttpClientName = "Enforcement";

    public string BaseUrl { get; set; } = string.Empty;
    public string DemoApiKey { get; set; } = string.Empty;
}
