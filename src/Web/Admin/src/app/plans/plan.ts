/** A plan definition as returned by the BFF (`/api/plans`), mirroring Plans' PlanResponse. */
export interface Plan {
  id: string;
  ownerTenantId: string;
  name: string;
  monthlyQuota: number;
  rateLimitCapacity: number;
  refillRatePerSecond: number;
}
