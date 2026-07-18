using Enforcement.Application.Check;
using Enforcement.Contracts.Check;

namespace Enforcement.Api.Endpoints;

internal static class CheckEndpoints
{
    internal static IEndpointRouteBuilder MapCheckEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/check", async (
            HttpContext ctx,
            CheckService checkService,
            CancellationToken ct) =>
        {
            var apiKey = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();

            if (string.IsNullOrWhiteSpace(apiKey))
                return Results.Problem(
                    title: "Missing API key",
                    detail: "Provide the API key in the X-Api-Key header.",
                    statusCode: StatusCodes.Status400BadRequest);

            var result = await checkService.CheckAsync(apiKey, ct);

            var response = result.IsAllowed
                ? new CheckResponse(
                    Decision: "allow",
                    Reason: null,
                    TenantId: result.Resolution!.TenantId,
                    Plan: new PlanSummary(
                        result.Resolution.PlanName,
                        result.Resolution.MonthlyQuota,
                        result.Resolution.RateLimitCapacity,
                        result.Resolution.RefillRatePerSecond),
                    Counters: new CounterState(
                        result.Counters!.RateLimitTokensRemaining,
                        result.Counters.QuotaRemaining))
                : new CheckResponse(
                    Decision: "deny",
                    Reason: result.Reason,
                    TenantId: null,
                    Plan: null,
                    Counters: null);

            return Results.Ok(response);
        });

        return app;
    }
}
