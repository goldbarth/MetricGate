import { Component, computed, inject } from '@angular/core';

import { EffectivePlans } from '../effective-plans';
import { EffectivePlan } from '../effective-plan';
import { Tenants } from '../../tenants/tenants';
import { TenantNode } from '../../tenants/tenant';

/**
 * Plan-inheritance view (#181), signal-first. For the selected tenant it shows its effective plan (its
 * own current assignment) alongside the parent's effective plan, which is the ceiling its limits derive
 * from. Own and inherited (parent-ceiling) limits are shown in distinct columns so the derivation is
 * legible.
 *
 * Consistent with backend resolution: the effective plan is the tenant's own assignment, never an
 * ancestor's — a tenant with no assignment shows "no plan" (not inherited values), exactly as the
 * Enforcement-facing resolution sees it. The parent ceiling is the direct parent's effective plan,
 * mirroring the ceiling check; there is no walk up the ancestor chain.
 */
@Component({
  selector: 'app-plan-inheritance',
  imports: [],
  templateUrl: './plan-inheritance.html',
  styleUrl: './plan-inheritance.css',
})
export class PlanInheritance {
  protected readonly effectivePlans = inject(EffectivePlans);
  protected readonly tenants = inject(Tenants);

  protected readonly selected = computed<TenantNode | null>(() => {
    const id = this.tenants.selectedTenantId();
    return id === null ? null : (this.tenants.nodes().find((n) => n.id === id) ?? null);
  });

  /** The selected tenant's own effective plan (its current assignment), or null when it has none. */
  protected readonly ownPlan = computed<EffectivePlan | null>(() => {
    const node = this.selected();
    return node === null ? null : this.effectivePlans.planFor(node.id);
  });

  /** The parent's effective plan — the ceiling the selected tenant's limits derive from. Null at the root or when the parent has no plan. */
  protected readonly parentPlan = computed<EffectivePlan | null>(() => {
    const node = this.selected();
    return node === null || node.parentId === null ? null : this.effectivePlans.planFor(node.parentId);
  });

  /**
   * A limit's draw as a percentage of the parent ceiling, for the meter fill width. Returns 0 when
   * either side is missing (no own plan, or no parent ceiling — the source rail is rendered open, not
   * as a full bar) and clamps to 100 so an equal-to-ceiling draw fills the track exactly.
   */
  protected drawPct(own: number | null | undefined, ceiling: number | null | undefined): number {
    if (own == null || ceiling == null || ceiling <= 0) {
      return 0;
    }
    return Math.min(100, (own / ceiling) * 100);
  }
}
