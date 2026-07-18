/**
 * The enforcement check contract as the BFF relays it from the Enforcement service (#184). The BFF
 * forwards the demo check with the server-held demo key and passes the decision back verbatim; these
 * shapes mirror the backend `CheckResponse` (camelCased by the JSON serializer).
 */

/** A decision is one of exactly these two — allow or deny; both arrive as HTTP 200. */
export type CheckDecision = 'allow' | 'deny';

/** The plan the resolved key draws on, present on an allow. Mirrors the backend `PlanSummary`. */
export interface CheckPlan {
  name: string;
  monthlyQuota: number;
  rateLimitCapacity: number;
  refillRatePerSecond: number;
}

/**
 * Remaining budget after a counted (allowed) request (#183): tokens left in the rate-limit bucket and
 * requests left in the monthly quota window. Present on an allow; a deny carries no counter state.
 */
export interface CheckCounters {
  rateLimitTokensRemaining: number;
  quotaRemaining: number;
}

/** The BFF's relayed check decision — allow or deny, with the plan and counters an allow carries. */
export interface CheckResponse {
  decision: CheckDecision;
  reason: string | null;
  tenantId: string | null;
  plan: CheckPlan | null;
  counters: CheckCounters | null;
}

/**
 * The outcome of asking the BFF to run a demo check: either an enforcement decision (allow or deny —
 * a deny is a decision, not a failure) or a transport/availability error to render. Keeping the two
 * apart lets the widget branch on the decision without conflating it with a backend-down state.
 */
export type CheckOutcome =
  | { kind: 'decision'; response: CheckResponse }
  | { kind: 'error'; message: string };

/**
 * One check recorded on the live history timeline (#185): the outcome plus the wall-clock instant it
 * was recorded. The instant is what makes the history time-dimensioned — plotting tokens against it
 * shows the bucket refilling in the gaps between requests, which an index axis would flatten away.
 */
export interface CheckSample {
  at: number;
  outcome: CheckOutcome;
}

/** Human wording for each backend deny reason (the `DenyReason` constants), for the decision readout. */
export function denyReasonLabel(reason: string | null): string {
  switch (reason) {
    case 'unknown_key':
      return 'Unknown API key';
    case 'revoked_key':
      return 'API key revoked';
    case 'quota_exceeded':
      return 'Monthly quota exhausted';
    case 'rate_limited':
      return 'Rate limit exceeded';
    default:
      // A deny always carries a reason; fall back to the raw code rather than an empty badge.
      return reason ?? 'Denied';
  }
}

/**
 * Maps a failed check call to a comprehensible message (src/Bff/CLAUDE.md). The demo edge answers 503
 * when no demo key is seeded (non-Development), 502 when the Enforcement service is unreachable, and
 * 401 when the session has lapsed; a status of 0 is a transport failure (backend down / offline).
 */
export function toCheckErrorMessage(status: number): string {
  switch (status) {
    case 503:
      return 'The demo check is not available in this environment.';
    case 502:
      return 'The enforcement service could not be reached.';
    case 401:
      return 'Your session has expired — reload to sign in again.';
    case 0:
      return 'Could not reach the server.';
    default:
      return 'The check could not be completed.';
  }
}
