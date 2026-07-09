import { Component, computed, effect, inject, signal } from '@angular/core';

import { AssignPlanResponse, Plans } from '../plans';
import { Plan } from '../plan';
import { Tenants } from '../../tenants/tenants';
import { TenantNode } from '../../tenants/tenant';
import { UiError } from '../../problem-details';

/**
 * Plan-assignment form (#179), signal-first. Assigns a plan to the currently selected tenant: submits
 * to the BFF, which authorizes first (the target tenant must lie within the caller's subtree, ADR-012)
 * and forwards to Plans. Plans applies the per-tenant ceiling check — a hard limit surfaced here as a
 * form-level error — or succeeds. On success the active assignment is reflected back in the view.
 *
 * The plan choices are the plans loaded for the selected tenant (the {@link Plans} list resource). The
 * non-blocking overbooking warning carried in a successful response is rendered separately in #180.
 */
@Component({
  selector: 'app-plan-assign',
  imports: [],
  templateUrl: './plan-assign.html',
  styleUrl: './plan-assign.css',
})
export class PlanAssign {
  protected readonly plans = inject(Plans);
  protected readonly tenants = inject(Tenants);

  /** The tenant the plan is assigned to — the current selection. */
  protected readonly target = computed<TenantNode | null>(() => {
    const id = this.tenants.selectedTenantId();
    return id === null ? null : (this.tenants.nodes().find((n) => n.id === id) ?? null);
  });

  protected readonly planId = signal<string>('');

  /** The chosen plan, resolved from the loaded list — drives the supply-spec readout before submit. */
  protected readonly selectedPlan = computed<Plan | null>(() => {
    const id = this.planId();
    return id === '' ? null : (this.plans.plans.value().find((p) => p.id === id) ?? null);
  });

  protected readonly submitting = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly assignment = signal<AssignPlanResponse | null>(null);

  /** Name of the assigned plan for the success notice, resolved from the loaded plan list. */
  protected readonly assignedPlanName = computed(() => {
    const assigned = this.assignment();
    if (assigned === null) {
      return null;
    }
    return this.plans.plans.value().find((p) => p.id === assigned.planId)?.name ?? assigned.planId;
  });

  /**
   * When the assignment goes live, as a reader would say it rather than as the wire carries it. Falls
   * back to the raw value when it isn't a parsable instant, so the notice never renders "Invalid Date".
   */
  protected readonly validFromLabel = computed<string>(() => {
    const assigned = this.assignment();
    if (assigned === null) {
      return '';
    }
    const instant = new Date(assigned.validFrom);
    return Number.isNaN(instant.getTime())
      ? assigned.validFrom
      : instant.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });
  });

  constructor() {
    // A shown assignment and the chosen plan belong to the selected tenant; when the selection changes,
    // clear them so a stale assignment isn't shown against, or submitted for, the wrong tenant.
    effect(() => {
      this.tenants.selectedTenantId();
      this.planId.set('');
      this.error.set(null);
      this.assignment.set(null);
    });
  }

  protected async submit(): Promise<void> {
    const target = this.target();
    if (target === null || this.submitting() || this.planId() === '') {
      return;
    }
    this.submitting.set(true);
    this.error.set(null);

    const result = await this.plans.assign(target.id, this.planId());

    this.submitting.set(false);

    if (result.kind === 'success') {
      this.assignment.set(result.assignment);
      this.planId.set('');
      return;
    }
    this.error.set(result.error);
  }
}
