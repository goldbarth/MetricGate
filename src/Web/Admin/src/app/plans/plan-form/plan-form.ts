import { Component, computed, effect, inject, signal } from '@angular/core';

import { Plans } from '../plans';
import { Plan } from '../plan';
import { Tenants } from '../../tenants/tenants';
import { UiError } from '../../problem-details';

/**
 * Plan-definition create/edit form (#178), signal-first. One form serves both flows:
 * - Create: the owner is the currently selected tenant; name and all three limits are entered, submitted
 *   to the BFF (root-admin only) which forwards to Plans.
 * - Edit: a plan picked from the list pre-fills the form; only the limits are editable (Plans' update
 *   contract is limits-only), submitted as a PATCH.
 *
 * Backend ProblemDetails are surfaced as form-level or per-field messages (the limit-validation errors
 * mark the exact field). A successful submit reloads the plan list via the Plans service.
 */
@Component({
  selector: 'app-plan-form',
  imports: [],
  templateUrl: './plan-form.html',
  styleUrl: './plan-form.css',
})
export class PlanForm {
  protected readonly plans = inject(Plans);
  protected readonly tenants = inject(Tenants);

  /** Null = create mode; a plan id = editing that plan. */
  protected readonly editingPlanId = signal<string | null>(null);

  protected readonly name = signal('');
  protected readonly monthlyQuota = signal(0);
  protected readonly rateLimitCapacity = signal(0);
  protected readonly refillRatePerSecond = signal(0);

  protected readonly submitting = signal(false);
  protected readonly error = signal<UiError | null>(null);

  /** The owner tenant for a new plan — the currently selected node. Create needs one. */
  protected readonly ownerId = computed(() => this.tenants.selectedTenantId());

  protected readonly isEditing = computed(() => this.editingPlanId() !== null);

  constructor() {
    // The form's context (the owner for a create, the plan being edited) belongs to the selected
    // tenant. When the selection changes, that context no longer applies, so reset to a fresh create
    // form — otherwise an in-progress edit would silently keep targeting the previous tenant's plan.
    effect(() => {
      this.tenants.selectedTenantId();
      this.startCreate();
    });
  }

  /** Switch the form to create mode for a fresh plan under the selected tenant. */
  protected startCreate(): void {
    this.editingPlanId.set(null);
    this.name.set('');
    this.monthlyQuota.set(0);
    this.rateLimitCapacity.set(0);
    this.refillRatePerSecond.set(0);
    this.error.set(null);
  }

  /** Switch the form to edit mode, pre-filled from the chosen plan (limits editable, name shown read-only). */
  protected startEdit(plan: Plan): void {
    this.editingPlanId.set(plan.id);
    this.name.set(plan.name);
    this.monthlyQuota.set(plan.monthlyQuota);
    this.rateLimitCapacity.set(plan.rateLimitCapacity);
    this.refillRatePerSecond.set(plan.refillRatePerSecond);
    this.error.set(null);
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) {
      return;
    }
    this.submitting.set(true);
    this.error.set(null);

    const editingId = this.editingPlanId();
    const limits = {
      monthlyQuota: this.monthlyQuota(),
      rateLimitCapacity: this.rateLimitCapacity(),
      refillRatePerSecond: this.refillRatePerSecond(),
    };

    let result: UiError | null;
    if (editingId !== null) {
      result = await this.plans.update(editingId, limits);
    } else {
      const owner = this.ownerId();
      if (owner === null) {
        this.submitting.set(false);
        this.error.set({ formError: 'Select a tenant to own the new plan.' });
        return;
      }
      result = await this.plans.create({ ownerTenantId: owner, name: this.name(), ...limits });
    }

    this.submitting.set(false);

    if (result === null) {
      this.startCreate();
      return;
    }
    this.error.set(result);
  }
}
