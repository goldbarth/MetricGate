using Microsoft.AspNetCore.Authorization;
using Usage.Api.Auth;
using Usage.Application.Reports;
using Usage.Domain.Aggregation;

namespace Usage.Api.Endpoints;

internal static class ReportEndpoints
{
    private const int DefaultPageSize = 100;
    private const int MaxPageSize = 1000;

    internal static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports/usage/{tenantId:guid}", async (
                Guid tenantId,
                string? granularity,
                DateTimeOffset? from,
                DateTimeOffset? to,
                DateTimeOffset? cursor,
                int? pageSize,
                IAuthorizationService authorization,
                IUsageReportQuery reportQuery,
                HttpContext httpContext,
                CancellationToken ct) =>
            {
                // Subtree authorization: caller must be the tenant or one of its
                // ancestors (root admins bypass).
                var authResult = await authorization.AuthorizeAsync(
                    httpContext.User, tenantId, new TenantSubtreeRequirement());
                if (!authResult.Succeeded)
                    return Results.Forbid();

                if (!TryParseGranularity(granularity, out var grain))
                    return Results.Problem(
                        title: "Invalid granularity",
                        detail: $"Unknown granularity '{granularity}'. Use Hourly, Daily, or Monthly.",
                        statusCode: StatusCodes.Status400BadRequest);

                var report = await reportQuery.GetSubtreeReportAsync(
                    tenantId, grain, from, to, cursor, NormalizePageSize(pageSize), ct);

                return Results.Ok(report);
            })
            .RequireAuthorization();

        return app;
    }

    private static bool TryParseGranularity(string? value, out AggregationGranularity granularity)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            granularity = AggregationGranularity.Daily;
            return true;
        }

        return Enum.TryParse(value, ignoreCase: true, out granularity) && Enum.IsDefined(granularity);
    }

    private static int NormalizePageSize(int? pageSize) =>
        pageSize is null or < 1 ? DefaultPageSize : Math.Min(pageSize.Value, MaxPageSize);
}
