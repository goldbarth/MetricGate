import { Injectable, signal } from '@angular/core';
import { httpResource } from '@angular/common/http';

import { TenantNode } from './tenant';

/**
 * Tenant subtree state for the admin slice (#174), signal-first per src/Bff/CLAUDE.md. The subtree
 * is an httpResource keyed on the selected-tenant signal: the loader re-runs automatically whenever
 * the selection changes, fetching the subtree rooted at that node (or the caller's own root when no
 * node is selected). The BFF scopes every response to the logged-in admin's subtree (ADR-012).
 */
@Injectable({ providedIn: 'root' })
export class Tenants {
  /** The selected node that roots the loaded subtree; null means the caller's own root. */
  readonly selectedTenantId = signal<string | null>(null);

  readonly subtree = httpResource<TenantNode[]>(
    () => {
      const id = this.selectedTenantId();
      const params: Record<string, string> = id ? { tenantId: id } : {};
      return { url: '/api/subtree', params };
    },
    { defaultValue: [] },
  );

  select(id: string | null): void {
    this.selectedTenantId.set(id);
  }
}
