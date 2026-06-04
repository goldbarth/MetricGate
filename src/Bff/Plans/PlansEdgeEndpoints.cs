using System.Net.Http.Json;
using Duende.Bff;

namespace Bff.Plans;

internal static class PlansEdgeEndpoints
{
    internal static IEndpointRouteBuilder MapPlansEdgeEndpoints(this IEndpointRouteBuilder app)
    {
        // Session-gated verification of the BFF → Plans Internal-JWT edge (#168). This is NOT a
        // forward/proxy of user operations (explicitly out of scope): it issues one fixed call to
        // Plans' Internal-scheme /internal/ping through the named "Plans" client, whose handler
        // attaches a minted Internal JWT, and reports whether Plans admitted the BFF. The echoed
        // subject confirms which service identity was accepted ("bff-service").
        //
        // RequireAuthorization + AsBffApiEndpoint mean an unauthenticated session is rejected with
        // 401 (the BFF API convention returns 401 rather than redirecting to login), satisfying
        // "a call without a logged-in session is rejected" without exposing an anonymous path.
        app.MapGet("/diagnostics/plans-edge",
            async (IHttpClientFactory httpClientFactory, CancellationToken ct) =>
            {
                var client = httpClientFactory.CreateClient(PlansClientOptions.HttpClientName);
                var response = await client.GetAsync("/internal/ping", ct);

                if (!response.IsSuccessStatusCode)
                {
                    return Results.Problem(
                        title: "BFF → Plans edge verification failed.",
                        statusCode: StatusCodes.Status502BadGateway,
                        detail: $"Plans rejected the Internal-scheme call with {(int)response.StatusCode}.");
                }

                var ping = await response.Content.ReadFromJsonAsync<PingResult>(ct);
                return Results.Ok(new { edge = "ok", caller = ping?.Caller });
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }

    private sealed record PingResult(string? Caller);
}
