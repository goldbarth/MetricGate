using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Bff.Auth;
using Bff.Plans;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Tests.Bff.Unit.Auth;

// The mutation path applying the shared containment rule (#176a). The rule itself is exercised
// exhaustively in SubtreeContainmentTests; here we assert the service gates roles first (no Plans
// call on a role failure), bypasses for root-admin, and 403s out-of-subtree targets.
public sealed class AdminAuthorizationServiceTests
{
    private static readonly string[] ResellerOrAbove = ["root-admin", "reseller-admin"];

    private static readonly Guid Caller = Guid.NewGuid();
    private static readonly Guid InSubtree = Guid.NewGuid();
    private static readonly Guid Foreign = Guid.NewGuid();

    // The caller's subtree as Plans would return it: caller + one descendant.
    private static readonly TenantNode[] CallerSubtree =
    [
        new(Caller, "Caller", "Reseller", null, DateTimeOffset.UnixEpoch),
        new(InSubtree, "Child", "Customer", Caller, DateTimeOffset.UnixEpoch),
    ];

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static ClaimsPrincipal User(string[] roles, Guid? tenantId)
    {
        var claims = roles.Select(r => new Claim(ClaimTypes.Role, r)).ToList();
        if (tenantId is { } t)
            claims.Add(new Claim(AdminAuthorizationService.TenantIdClaim, t.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test"));
    }

    private static (AdminAuthorizationService Sut, IHttpClientFactory Factory) Build()
    {
        var handler = new StubHandler(CallerSubtree);
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://plans.test") };
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(client);
        var sut = new AdminAuthorizationService(new SubtreeResolver(factory), NullLogger<AdminAuthorizationService>.Instance);
        return (sut, factory);
    }

    // ── Tests ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TargetInSubtree_WithRole_Allows()
    {
        var (sut, _) = Build();
        var result = await sut.IsAuthorizedAsync(User(["reseller-admin"], Caller), ResellerOrAbove, InSubtree);
        result.ShouldBeTrue();
    }

    [Fact]
    public async Task TargetOutsideSubtree_Denies()
    {
        var (sut, _) = Build();
        var result = await sut.IsAuthorizedAsync(User(["reseller-admin"], Caller), ResellerOrAbove, Foreign);
        result.ShouldBeFalse();
    }

    // Parity with the V1 Plans handler test (#15): a reseller cannot act on a tenant outside its
    // subtree. For tenant creation (#176b) the target is the chosen parent, so a foreign parent is
    // denied — the create never reaches Plans.
    [Fact]
    public async Task Reseller_CannotCreateUnderForeignParent_Denies()
    {
        var (sut, _) = Build();
        var foreignParent = Foreign;
        var result = await sut.IsAuthorizedAsync(User(["reseller-admin"], Caller), ResellerOrAbove, foreignParent);
        result.ShouldBeFalse();
    }

    // Parity with the V1 Plans handler test (#15) for the move path (#177). A move is authorized on
    // BOTH ends: the moved tenant and the target parent must each lie within the caller's subtree, so
    // the endpoint calls IsAuthorizedAsync once per end. These two tests cover each end independently —
    // a reseller cannot move a tenant out of its subtree, nor into a foreign one. Either failure 403s
    // at the BFF and never reaches Plans.
    [Fact]
    public async Task Reseller_CannotMoveTenantOutsideSubtree_Denies()
    {
        var (sut, _) = Build();
        // The moved tenant itself is foreign — the first end of the move check.
        var result = await sut.IsAuthorizedAsync(User(["reseller-admin"], Caller), ResellerOrAbove, Foreign);
        result.ShouldBeFalse();
    }

    [Fact]
    public async Task Reseller_CannotMoveUnderForeignParent_Denies()
    {
        var (sut, _) = Build();
        // The target parent is foreign — the second end of the move check.
        var foreignParent = Foreign;
        var result = await sut.IsAuthorizedAsync(User(["reseller-admin"], Caller), ResellerOrAbove, foreignParent);
        result.ShouldBeFalse();
    }

    [Fact]
    public async Task InsufficientRole_Denies_WithoutCallingPlans()
    {
        var (sut, factory) = Build();
        var result = await sut.IsAuthorizedAsync(User(["customer-admin"], Caller), ResellerOrAbove, InSubtree);

        result.ShouldBeFalse();
        factory.DidNotReceive().CreateClient(Arg.Any<string>());
    }

    [Fact]
    public async Task RootAdmin_Bypasses_SubtreeCheck()
    {
        var (sut, factory) = Build();
        var result = await sut.IsAuthorizedAsync(User(["root-admin"], Caller), ResellerOrAbove, Foreign);

        result.ShouldBeTrue();
        factory.DidNotReceive().CreateClient(Arg.Any<string>());
    }

    [Fact]
    public async Task MissingTenantClaim_Denies()
    {
        var (sut, _) = Build();
        var result = await sut.IsAuthorizedAsync(User(["reseller-admin"], tenantId: null), ResellerOrAbove, InSubtree);
        result.ShouldBeFalse();
    }

    private sealed class StubHandler(IReadOnlyList<TenantNode> nodes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(nodes), Encoding.UTF8, "application/json"),
            });
    }
}
