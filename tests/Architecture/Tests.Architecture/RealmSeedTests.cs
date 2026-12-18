using System.Text.Json;
using Shouldly;

namespace Tests.Architecture;

// Static guard for the Keycloak realm seed (infra/keycloak/realm-export.json). It pins the
// configuration of the Rails OIDC client (#244); the runtime behaviour is verified against Keycloak.
public class RealmSeedTests
{
    [Fact]
    public void WebClientIsConfidentialCodeFlowWithPkce()
    {
        var client = FindClient("metricgate-web");

        client.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        client.GetProperty("publicClient").GetBoolean().ShouldBeFalse();
        client.GetProperty("secret").GetString().ShouldBe("metricgate-web-secret");
        client.GetProperty("standardFlowEnabled").GetBoolean().ShouldBeTrue();
        client.GetProperty("implicitFlowEnabled").GetBoolean().ShouldBeFalse();
        client.GetProperty("directAccessGrantsEnabled").GetBoolean().ShouldBeFalse();
        client.GetProperty("serviceAccountsEnabled").GetBoolean().ShouldBeFalse();
        client.GetProperty("attributes").GetProperty("pkce.code.challenge.method").GetString().ShouldBe("S256");
    }

    [Fact]
    public void WebClientUsesExactRedirectAndPostLogoutUris()
    {
        var client = FindClient("metricgate-web");

        Strings(client.GetProperty("redirectUris"))
            .ShouldBe(["https://localhost:7004/auth/openid_connect/callback"]);
        client.GetProperty("attributes").GetProperty("post.logout.redirect.uris").GetString()
            .ShouldBe("https://localhost:7004/");
    }

    [Fact]
    public void WebClientIssuesRealmRolesAndTenantIdLikeAdminClient()
    {
        var web = FindClient("metricgate-web");
        var admin = FindClient("metricgate-admin");

        Strings(web.GetProperty("defaultClientScopes")).ShouldContain("roles");
        TenantIdMapper(web).GetRawText().ShouldBe(TenantIdMapper(admin).GetRawText());
    }

    private static JsonElement TenantIdMapper(JsonElement client) =>
        client.GetProperty("protocolMappers").EnumerateArray()
            .Single(m => m.GetProperty("name").GetString() == "tenant-id")
            .GetProperty("config");

    private static string?[] Strings(JsonElement array) =>
        array.EnumerateArray().Select(e => e.GetString()).ToArray();

    private static JsonElement FindClient(string clientId)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MetricGate.slnx")))
        {
            root = root.Parent;
        }

        root.ShouldNotBeNull("The tests must run from a build of MetricGate.slnx");
        var path = Path.Combine(root.FullName, "infra", "keycloak", "realm-export.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.GetProperty("clients").EnumerateArray()
            .Single(c => c.GetProperty("clientId").GetString() == clientId)
            .Clone();
    }
}
