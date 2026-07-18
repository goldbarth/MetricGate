namespace Enforcement.Application.RateLimit;

// Outcome of a token-bucket check: whether the request was admitted and how many
// tokens remain in the bucket afterwards (fractional, since refill is time-based).
public sealed record RateLimitResult(bool Allowed, double TokensRemaining);
