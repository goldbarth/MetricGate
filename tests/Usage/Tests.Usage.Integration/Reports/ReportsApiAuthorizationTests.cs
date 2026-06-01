using System.Net;
using Shouldly;
using Tests.Usage.Integration.Infrastructure;
using Usage.Domain.Hierarchy;

namespace Tests.Usage.Integration.Reports;

public sealed class ReportsApiAuthorizationTests(UsageWebApplicationFactory factory)
    : IClassFixture<UsageWebApplicationFactory>
{
    // ── Reseller reads a sub-tenant ──

    [Fact]
    public async Task Reseller_CanRead_SubTenantReport()
    {
        var tree = await SeedTreeAsync();

        var response = await Get(callerTenant: tree.Reseller, role: "reseller-admin", target: tree.Customer1);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ── Customer cannot read a sibling ──

    [Fact]
    public async Task Customer_CannotRead_OtherCustomerReport_Forbidden()
    {
        var tree = await SeedTreeAsync();

        var response = await Get(callerTenant: tree.Customer1, role: "customer-admin", target: tree.Customer2);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ── Customer reads own ──

    [Fact]
    public async Task Customer_CanRead_OwnReport()
    {
        var tree = await SeedTreeAsync();

        var response = await Get(callerTenant: tree.Customer1, role: "customer-admin", target: tree.Customer1);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ── Root admin reads anything ──

    [Fact]
    public async Task RootAdmin_CanRead_AnyReport()
    {
        var tree = await SeedTreeAsync();

        var response = await Get(callerTenant: null, role: "root-admin", target: tree.Customer2);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ── Unauthenticated ──

    [Fact]
    public async Task Unauthenticated_IsRejected()
    {
        var tree = await SeedTreeAsync();

        var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/reports/usage/{tree.Customer1}?granularity=Hourly");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ── Helpers ──

    private async Task<HttpResponseMessage> Get(Guid? callerTenant, string role, Guid target)
    {
        var client = factory.CreateClient();
        if (callerTenant is { } tenant)
            client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, tenant.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, role);

        return await client.GetAsync($"/api/reports/usage/{target}?granularity=Hourly");
    }

    private async Task<Tree> SeedTreeAsync()
    {
        var tree = new Tree(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using var db = factory.CreateDbContext();
        db.TenantHierarchy.AddRange(
            new TenantHierarchyReadModel(tree.Root, null, "Root", "Root", now),
            new TenantHierarchyReadModel(tree.Reseller, tree.Root, "Reseller", "Reseller", now),
            new TenantHierarchyReadModel(tree.Customer1, tree.Reseller, "Customer", "C1", now),
            new TenantHierarchyReadModel(tree.Customer2, tree.Reseller, "Customer", "C2", now));
        await db.SaveChangesAsync();

        return tree;
    }

    private sealed record Tree(Guid Root, Guid Reseller, Guid Customer1, Guid Customer2);
}
