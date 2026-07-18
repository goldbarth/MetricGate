using System.Net;
using Microsoft.AspNetCore.WebUtilities;
using Shouldly;

using Tests.Bff.Integration.AuthFlow;

namespace Tests.Bff.Integration;

/// <summary>
/// End-to-end tests for the BFF's auth flow (#186), driving real HTTP through the genuine cookie + OIDC
/// pipeline and Duende.BFF's management endpoints against the in-process <see cref="FakeIdentityProvider"/>.
/// Covers login initiation, the code→session callback, the session/user endpoint, logout, and the
/// token-acquisition failure path. CSRF rejection and subtree-isolation 403s are covered against the
/// authorization factory in their own suites (CheckDemoTests and the *AuthorizationTests).
/// </summary>
public sealed class AuthFlowTests
{
    /// <summary>Drives the challenge → callback round-trip, leaving the client holding a session cookie.</summary>
    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, AuthFlowApplicationFactory factory)
    {
        var challenge = await client.GetAsync("/bff/login?returnUrl=/");
        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);

        var authorize = challenge.Headers.Location!;
        var query = QueryHelpers.ParseQuery(authorize.Query);

        // The handler generated a nonce for this flow; the issued id_token must echo it back.
        factory.IdentityProvider.PendingNonce = query["nonce"]!;

        var state = query["state"].ToString();
        return await client.GetAsync($"/signin-oidc?code=fake-code&state={Uri.EscapeDataString(state)}");
    }

    // ── Login initiation ────────────────────────────────────────────────────────

    [Fact]
    public async Task Login_RedirectsToIdentityProviderAuthorizeEndpoint()
    {
        using var factory = new AuthFlowApplicationFactory();
        using var client = factory.CreateBrowser();

        var response = await client.GetAsync("/bff/login?returnUrl=/");

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var location = response.Headers.Location!;
        location.GetLeftPart(UriPartial.Path).ShouldBe($"{FakeIdentityProvider.Authority}/authorize");

        var query = QueryHelpers.ParseQuery(location.Query);
        query["client_id"].ToString().ShouldBe("metricgate-admin");
        query["response_type"].ToString().ShouldBe("code");
        query["redirect_uri"].ToString().ShouldBe("https://localhost/signin-oidc");
        query["code_challenge"].ToString().ShouldNotBeNullOrEmpty(); // PKCE is active
    }

    // ── Session absent ───────────────────────────────────────────────────────────

    [Fact]
    public async Task User_WithoutSession_ReturnsUnauthorized()
    {
        using var factory = new AuthFlowApplicationFactory();
        using var client = factory.CreateBrowser();

        var response = await client.GetAsync("/bff/user");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ── Happy path: code → session ───────────────────────────────────────────────

    [Fact]
    public async Task LoginCallback_EstablishesAnAuthenticatedSession()
    {
        using var factory = new AuthFlowApplicationFactory();
        using var client = factory.CreateBrowser();

        var callback = await LoginAsync(client, factory);

        // The callback signs the user in and redirects to the original returnUrl.
        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        callback.Headers.Location!.ToString().ShouldBe("/");

        // The session now resolves: /bff/user returns the signed-in identity.
        var user = await client.GetAsync("/bff/user");
        user.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await user.Content.ReadAsStringAsync();
        body.ShouldContain(FakeIdentityProvider.Username);
    }

    // ── Logout ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Logout_EndsTheSession()
    {
        using var factory = new AuthFlowApplicationFactory();
        using var client = factory.CreateBrowser();

        await LoginAsync(client, factory);
        (await client.GetAsync("/bff/user")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var logout = await client.GetAsync("/bff/logout?returnUrl=/");
        logout.StatusCode.ShouldBe(HttpStatusCode.Redirect);

        // After logout the session is gone: the user endpoint is unauthorized again.
        (await client.GetAsync("/bff/user")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ── Token-acquisition failure ────────────────────────────────────────────────

    [Fact]
    public async Task LoginCallback_WhenIdentityProviderRejectsTheCode_LeavesUserUnauthenticated()
    {
        using var factory = new AuthFlowApplicationFactory();
        using var client = factory.CreateBrowser();

        // The IdP rejects the back-channel code exchange (invalid_grant) — the same token-endpoint
        // failure a refresh would hit; this BFF forwards internal JWTs, so this is where a failed
        // token acquisition surfaces. No session must be established.
        factory.IdentityProvider.FailTokenExchange = true;

        await LoginAsync(client, factory);

        (await client.GetAsync("/bff/user")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
