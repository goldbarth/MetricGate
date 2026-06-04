using System.Net.Http.Json;

namespace Bff.Plans;

/// <summary>A tenant node as returned by Plans' internal subtree endpoint (adjacency via ParentId).</summary>
public sealed record TenantNode(Guid Id, string Name, string Type, Guid? ParentId, DateTimeOffset CreatedAt);

/// <summary>
/// Fetches a tenant's subtree from Plans over the Internal-JWT edge (#168). This is the single place
/// the BFF acquires hierarchy data; it does <b>not</b> decide containment — that rule lives in
/// <see cref="Bff.Auth.SubtreeContainment"/>. Both the read path (#174) and the admin authorization
/// check (#176a) fetch through here and apply the shared rule independently (ADR-012).
/// </summary>
public sealed class SubtreeResolver(IHttpClientFactory httpClientFactory)
{
    public async Task<IReadOnlyList<TenantNode>> GetSubtreeAsync(Guid root, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
        return await client.GetFromJsonAsync<List<TenantNode>>($"/internal/tenants/{root}/subtree", ct) ?? [];
    }
}
