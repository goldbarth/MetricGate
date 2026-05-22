namespace Enforcement.Domain.Check;

public static class DenyReason
{
    public const string UnknownKey   = "unknown_key";
    public const string RevokedKey   = "revoked_key";
    public const string QuotaExceeded = "quota_exceeded";
    public const string RateLimited  = "rate_limited";
}
