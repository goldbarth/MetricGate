using Microsoft.Extensions.Options;
using Duende.Bff;

namespace Bff.Enforcement;

internal static class CheckEndpoints
{
    internal static IEndpointRouteBuilder MapCheckEndpoints(this IEndpointRouteBuilder app)
    {
        // Demo check widget edge (#184). Fires one enforcement decision at the Enforcement check API
        // using the server-held demo key and relays the decision back to the widget. It is a POST
        // because the check mutates counter state (it consumes a rate-limit token and increments the
        // quota window), so it carries anti-forgery protection like any other mutating BFF endpoint
        // (AsBffApiEndpoint, #167). The demo key stays server-side — the browser never sees key
        // material (src/Bff/CLAUDE.md); the widget only asks the BFF to run a check.
        app.MapPost("/api/check",
            async (
                IOptions<EnforcementClientOptions> options,
                IHttpClientFactory httpClientFactory,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("Bff.Enforcement.Check");
                var demoApiKey = options.Value.DemoApiKey;

                // The demo key is seeded only in Development; outside it, the widget has nothing to
                // fire and the endpoint reports the demo as unavailable rather than calling Enforcement.
                if (string.IsNullOrWhiteSpace(demoApiKey))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status503ServiceUnavailable,
                        title: "The demo check is not available in this environment.");
                }

                var client = httpClientFactory.CreateClient(EnforcementClientOptions.HttpClientName);
                using var request = new HttpRequestMessage(HttpMethod.Post, "/check");
                request.Headers.Add("X-Api-Key", demoApiKey);

                HttpResponseMessage response;
                try
                {
                    response = await client.SendAsync(request, ct);
                }
                catch (HttpRequestException ex)
                {
                    // The Enforcement service is unreachable — surface a clean gateway error the widget
                    // renders as "backend down", never an unhandled 500. No key material is logged.
                    logger.LogWarning(ex, "Demo check could not reach the Enforcement service.");
                    return Results.Problem(
                        statusCode: StatusCodes.Status502BadGateway,
                        title: "The enforcement service could not be reached.");
                }

                using (response)
                {
                    // Enforcement answers 200 for both allow and deny (a deny is a decision, not an
                    // HTTP error); relay its body and status verbatim so the widget branches on the
                    // decision it carries.
                    var body = await response.Content.ReadAsStringAsync(ct);
                    if (string.IsNullOrEmpty(body))
                        return Results.StatusCode((int)response.StatusCode);

                    var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
                    return Results.Content(body, contentType, statusCode: (int)response.StatusCode);
                }
            })
            .RequireAuthorization()
            .AsBffApiEndpoint();

        return app;
    }
}
