import { Component, computed, inject, signal } from '@angular/core';

import { Tenants } from '../tenants';
import { TenantNode } from '../tenant';
import { UiError } from '../../problem-details';

/**
 * Move-tenant form (#177), signal-first. Re-parents the currently selected node: submits to the BFF,
 * which authorizes both ends of the move (the moved tenant and the target parent must each lie within
 * the caller's subtree, ADR-012) and forwards to Plans. Backend ProblemDetails (depth/cycle/type) are
 * surfaced as form-level or per-field messages; a successful move reloads the subtree via the Tenants
 * service, so the relocated tenant and its descendants re-render under the new parent.
 *
 * The target dropdown excludes the moved tenant itself but keeps its descendants selectable on purpose:
 * a move into a descendant is a cycle, and the resulting backend error is exactly what the UI must
 * surface clearly (acceptance criterion). Depth and type violations are likewise left to the backend.
 */
@Component({
  selector: 'app-tenant-move',
  imports: [],
  templateUrl: './tenant-move.html',
  styleUrl: './tenant-move.css',
})
export class TenantMove {
  protected readonly tenants = inject(Tenants);

  /** The node being moved — the current selection. Null when nothing is selected. */
  protected readonly moved = computed<TenantNode | null>(() => {
    const id = this.tenants.selectedTenantId();
    return id === null ? null : (this.tenants.nodes().find((n) => n.id === id) ?? null);
  });

  /** Candidate parents: every loaded node except the moved tenant itself. */
  protected readonly candidates = computed<TenantNode[]>(() => {
    const movedId = this.tenants.selectedTenantId();
    return this.tenants.nodes().filter((n) => n.id !== movedId);
  });

  protected readonly newParentId = signal<string>('');

  protected readonly submitting = signal(false);
  protected readonly error = signal<UiError | null>(null);

  /** The feeder the tenant hangs off today. Null at a root, which has no parent to reroute from. */
  protected readonly currentParent = computed<TenantNode | null>(() => {
    const parentId = this.moved()?.parentId ?? null;
    return parentId === null ? null : (this.tenants.nodes().find((n) => n.id === parentId) ?? null);
  });

  /** The feeder the tenant would hang off after the move, once one is chosen. */
  protected readonly newParent = computed<TenantNode | null>(() => {
    const id = this.newParentId();
    return id === '' ? null : (this.tenants.nodes().find((n) => n.id === id) ?? null);
  });

  protected async submit(): Promise<void> {
    const moved = this.moved();
    if (moved === null || this.submitting() || this.newParentId() === '') {
      return;
    }
    this.submitting.set(true);
    this.error.set(null);

    const result = await this.tenants.move(moved.id, { newParentId: this.newParentId() });

    this.submitting.set(false);

    if (result === null) {
      this.newParentId.set('');
      return;
    }
    this.error.set(result);
  }
}
