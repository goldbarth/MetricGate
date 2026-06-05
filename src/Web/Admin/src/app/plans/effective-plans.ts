import { computed, Injectable } from '@angular/core';
import { httpResource } from '@angular/common/http';

import { EffectivePlan, EffectivePlanEntry } from './effective-plan';

/**
 * Effective-plan state for the admin inheritance view (#181), signal-first per src/Bff/CLAUDE.md.
 *
 * An httpResource over the caller's whole subtree: each entry is a tenant's effective plan (its own
 * current assignment, or null) as the BFF scopes and returns it. The view joins these on the loaded
 * subtree to present the parent-ceiling relationship — own vs inherited-from-parent — without inventing
 * any ancestor inheritance the backend resolution does not have.
 */
@Injectable({ providedIn: 'root' })
export class EffectivePlans {
  readonly entries = httpResource<EffectivePlanEntry[]>(() => ({ url: '/api/effective-plans' }), {
    defaultValue: [],
  });

  /** Effective plan by tenant id (null when the tenant has no own assignment), for O(1) lookup. */
  private readonly byTenant = computed(
    () => new Map(this.entries.value().map((e) => [e.tenantId, e.plan])),
  );

  /** The tenant's own effective plan, or null when it has none. */
  planFor(tenantId: string): EffectivePlan | null {
    return this.byTenant().get(tenantId) ?? null;
  }
}
