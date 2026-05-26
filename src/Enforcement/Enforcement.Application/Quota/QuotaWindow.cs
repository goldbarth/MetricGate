namespace Enforcement.Application.Quota;

public sealed record QuotaWindow(string KeySegment, TimeSpan Ttl);
