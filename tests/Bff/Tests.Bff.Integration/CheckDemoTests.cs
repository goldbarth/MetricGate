using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace Tests.Bff.Integration;

/// <summary>
/// End-to-end tests for the demo check edge (#184), driving real HTTP through the full BFF pipeline.
/// The widget asks the BFF to run one enforcement decision; the BFF attaches the server-held demo key
/// (never exposed to the browser) and relays the decision verbatim. The Enforcement edge is stubbed;
/// only the BFF's own forwarding, key attachment, anti-forgery, and auth are under test.
/// </summary>
public sealed class CheckDemoTests
{
    private const string CsrfHeaderName = "X-CSRF";
    private const string CsrfHeaderValue = "1";

    private static HttpClient CreateClient(BffApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(CsrfHeaderName, CsrfHeaderValue);
        return client;
    }

    private sealed record CheckResponse(string Decision, string? Reason, CountersDto? Counters);
    private sealed record CountersDto(double RateLimitTokensRemaining, long QuotaRemaining);

    // ── Happy path: forwards with the demo key and relays the decision ──────────

    [Fact]
    public async Task Check_ForwardsToEnforcement_WithServerHeldDemoKey()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        var response = await client.PostAsync("/api/check", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.EnforcementHandler.CheckCount.ShouldBe(1);
        factory.EnforcementHandler.LastApiKey.ShouldBe("demo-metricgate-key");
    }

    [Fact]
    public async Task Check_RelaysDecisionAndCounterState()
    {
        using var factory = new BffApplicationFactory();
        using var client = CreateClient(factory);

        var response = await client.PostAsync("/api/check", content: null);
        var body = await response.Content.ReadFromJsonAsync<CheckResponse>();

        body.ShouldNotBeNull();
        body!.Decision.ShouldBe("allow");
        body.Counters.ShouldNotBeNull();
        body.Counters!.RateLimitTokensRemaining.ShouldBe(9.0);
        body.Counters.QuotaRemaining.ShouldBe(999);
    }

    // ── Demo unavailable when no key is configured ──────────────────────────────

    [Fact]
    public async Task Check_WithoutConfiguredDemoKey_Returns503_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory { DemoApiKey = "" };
        using var client = CreateClient(factory);

        var response = await client.PostAsync("/api/check", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        factory.EnforcementHandler.CheckCount.ShouldBe(0);
    }

    // ── Anti-forgery: a mutating call without the CSRF header is rejected ────────

    [Fact]
    public async Task Check_WithoutCsrfHeader_IsRejected_AndDoesNotForward()
    {
        using var factory = new BffApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/api/check", content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        factory.EnforcementHandler.CheckCount.ShouldBe(0);
    }
}
