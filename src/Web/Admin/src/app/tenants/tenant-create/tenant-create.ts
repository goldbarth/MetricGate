import { Component, inject, signal } from '@angular/core';

import { Tenants } from '../tenants';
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

  protected readonly name = signal('');
  protected readonly type = signal('Customer');
  // Default the parent to the currently selected node, so creation targets where the admin is looking.
  protected readonly parentId = signal<string>(this.tenants.selectedTenantId() ?? '');

  protected readonly submitting = signal(false);
  protected readonly error = signal<UiError | null>(null);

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
