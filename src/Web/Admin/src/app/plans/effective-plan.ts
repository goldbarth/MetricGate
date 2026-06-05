/** The limits of a tenant's effective plan, as returned by the BFF (`/api/effective-plans`). */
export interface EffectivePlan {
  planId: string;
  name: string;
  monthlyQuota: number;
  rateLimitCapacity: number;
  refillRatePerSecond: number;
}

/**
 * A tenant's effective plan: its own current assignment, or null when it has none. There is no
 * inheritance up the ancestor chain — null means "no effective plan", exactly as the Enforcement-facing
 * resolution sees it. The parent-ceiling relationship is derived in the view by joining on the subtree.
 */
export interface EffectivePlanEntry {
  tenantId: string;
  plan: EffectivePlan | null;
}
