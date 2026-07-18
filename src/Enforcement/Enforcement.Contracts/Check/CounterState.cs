namespace Enforcement.Contracts.Check;

// Remaining budget reported on an allow decision (V2 addition, #183):
// tokens left in the rate-limit bucket and requests left in the monthly quota window.
public sealed record CounterState(
    double RateLimitTokensRemaining,
    long QuotaRemaining
);
