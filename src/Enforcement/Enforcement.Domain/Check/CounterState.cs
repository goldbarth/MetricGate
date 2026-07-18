namespace Enforcement.Domain.Check;

// Snapshot of the tenant's remaining budget after a counted (allowed) request:
// tokens left in the rate-limit bucket and requests left in the monthly quota window.
public sealed record CounterState(
    double RateLimitTokensRemaining,
    long QuotaRemaining
);
