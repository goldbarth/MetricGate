namespace Usage.Contracts.Reports;

/// <summary>
/// A page of usage report rows for a tenant subtree. <see cref="NextCursor"/> is the
/// last period of this page; pass it back as the cursor to fetch the next page, or
/// null when there are no more rows.
/// </summary>
public sealed record UsageReportResponse(
    IReadOnlyList<UsageReportItem> Items,
    DateTimeOffset? NextCursor);

/// <summary>Aggregated usage for one period, summed over the tenant subtree.</summary>
public sealed record UsageReportItem(
    DateTimeOffset Period,
    long TotalCalls,
    long AllowedCalls,
    long DeniedCalls);
