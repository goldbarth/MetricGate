using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Enforcement.Application.Check;
using Enforcement.Domain.Check;

namespace Enforcement.Infrastructure.Check;

public sealed class PlansHttpClient(HttpClient httpClient, InternalJwtGenerator jwtGenerator) : IPlansClient
{
    public async Task<KeyResolution?> ResolveAsync(string apiKeyHash, CancellationToken ct = default)
    {
        httpClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", jwtGenerator.Generate());

        var response = await httpClient.GetAsync($"/internal/resolve/{apiKeyHash}", ct);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        var dto = await response.Content.ReadFromJsonAsync<PlansResolutionDto>(ct);
        if (dto is null)
            return null;

        return new KeyResolution(
            dto.ApiKeyId,
            dto.TenantId,
            dto.PlanId,
            dto.PlanName,
            dto.MonthlyQuota,
            dto.RateLimitCapacity,
            dto.RefillRatePerSecond,
            dto.IsRevoked);
    }

    private sealed record PlansResolutionDto(
        Guid ApiKeyId,
        Guid TenantId,
        Guid PlanId,
        string PlanName,
        long MonthlyQuota,
        int RateLimitCapacity,
        double RefillRatePerSecond,
        [property: JsonPropertyName("isRevoked")] bool IsRevoked);
}
