import { Component, computed, inject, signal } from '@angular/core';

import { Tenants } from '../tenants';
import { TenantNode } from '../tenant';
import { UiError } from '../../problem-details';

/**
 * Create-tenant form (#176b), signal-first. Submits to the BFF, which authorizes (role + the chosen
 * parent within the caller's subtree) and forwards to Plans. Backend ProblemDetails are surfaced as
 * form-level or per-field messages; a successful create reloads the subtree via the Tenants service.
 */
@Component({
  selector: 'app-tenant-create',
  imports: [],
  templateUrl: './tenant-create.html',
  styleUrl: './tenant-create.css',
})
export class TenantCreate {
  protected readonly tenants = inject(Tenants);

  protected readonly types = ['Root', 'Reseller', 'SubReseller', 'Customer'];

  /** The four rungs of the depth gauge, filled up to the chosen tier. */
  protected readonly rungs = [1, 2, 3, 4];

  protected readonly name = signal('');
  protected readonly type = signal('Customer');
  // Default the parent to the currently selected node, so creation targets where the admin is looking.
  protected readonly parentId = signal<string>(this.tenants.selectedTenantId() ?? '');

  protected readonly submitting = signal(false);
  protected readonly error = signal<UiError | null>(null);

  /** The chosen parent, resolved from the loaded subtree — the rail the new tap is spliced into. */
  protected readonly parent = computed<TenantNode | null>(() => {
    const id = this.parentId();
    return id === '' ? null : (this.tenants.nodes().find((n) => n.id === id) ?? null);
  });

  /** How far down the ramp a tier sits (Root = 1 … Customer = 4), for the depth gauge. */
  protected depthOf(type: string): number {
    return Math.max(1, this.types.indexOf(type) + 1);
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) {
      return;
    }
    this.submitting.set(true);
    this.error.set(null);

    const result = await this.tenants.create({
      name: this.name(),
      type: this.type(),
      parentId: this.parentId(),
    });

    this.submitting.set(false);

    if (result === null) {
      this.name.set('');
      return;
    }
    this.error.set(result);
  }
}
