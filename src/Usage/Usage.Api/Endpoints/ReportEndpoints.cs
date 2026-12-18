using Microsoft.AspNetCore.Authorization;
using Usage.Api.Auth;
using Usage.Application.Reports;
using Usage.Domain.Aggregation;

namespace Usage.Api.Endpoints;

internal static class ReportEndpoints
{
    private const int DefaultPageSize = 100;
    private const int MaxPageSize = 1000;
    private const string OpenApiTag = "Usage.Api";

    internal static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        // Method-group handlers would otherwise be tagged with their declaring type; keep the
        // application-name tag the published Usage contract already uses.
        var reports = app.MapGroup(string.Empty).WithTags(OpenApiTag);

        reports.MapGet("/api/reports/usage/{tenantId:guid}", GetUserReportAsync)
            .RequireAuthorization();

        // Service-to-service variant for the Rails frontend (#243), authenticated by an Internal JWT.
        reports.MapGet("/internal/reports/usage/{tenantId:guid}", GetInternalReportAsync)
            .RequireAuthorization(Policies.Internal);

        return app;
    }

    private static async Task<IResult> GetUserReportAsync(
        Guid tenantId,
        string? granularity,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? cursor,
        int? pageSize,
        IAuthorizationService authorization,
        IUsageReportQuery reportQuery,
        HttpContext httpContext,
        CancellationToken ct)
    {
        // Subtree authorization: caller must be the tenant or one of its
        // ancestors (root admins bypass).
        var authResult = await authorization.AuthorizeAsync(
            httpContext.User, tenantId, new TenantSubtreeRequirement());
        if (!authResult.Succeeded)
            return Results.Forbid();

        return await GetReportAsync(reportQuery, tenantId, granularity, from, to, cursor, pageSize, ct);
    }

    // The caller is a service identified by its Internal JWT; user authorization (role and
    // subtree) is the caller's responsibility (ADR-012/ADR-014), so no subtree check happens here.
    private static Task<IResult> GetInternalReportAsync(
        Guid tenantId,
        string? granularity,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? cursor,
        int? pageSize,
        IUsageReportQuery reportQuery,
        CancellationToken ct) =>
        GetReportAsync(reportQuery, tenantId, granularity, from, to, cursor, pageSize, ct);

    // Shared by both report endpoints so their query semantics cannot drift.
    private static async Task<IResult> GetReportAsync(
        IUsageReportQuery reportQuery,
        Guid tenantId,
        string? granularity,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? cursor,
        int? pageSize,
        CancellationToken ct)
    {
        if (!TryParseGranularity(granularity, out var grain))
            return Results.Problem(
                title: "Invalid granularity",
                detail: $"Unknown granularity '{granularity}'. Use Hourly, Daily, or Monthly.",
                statusCode: StatusCodes.Status400BadRequest);

        var report = await reportQuery.GetSubtreeReportAsync(
            tenantId, grain, from, to, cursor, NormalizePageSize(pageSize), ct);

        return Results.Ok(report);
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
