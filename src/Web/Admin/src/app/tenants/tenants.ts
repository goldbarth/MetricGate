import { computed, inject, Injectable, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse, httpResource } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

import { TenantNode } from './tenant';
import { moveTenantMessages, ProblemDetails, toUiError, UiError } from '../problem-details';

/** A create-tenant request submitted to the BFF (`POST /api/tenants`). */
export interface CreateTenantRequest {
  name: string;
  type: string;
  parentId: string;
}

/** A move-tenant request submitted to the BFF (`PATCH /api/tenants/{id}/parent`). */
export interface MoveTenantRequest {
  newParentId: string;
}

/**
 * Tenant subtree state for the admin slice (#174/#175), signal-first per src/Bff/CLAUDE.md.
 *
 * The subtree is an httpResource keyed on the {@link viewRoot} signal: the loader re-runs
 * automatically whenever the viewed root changes, fetching the subtree rooted there (or the
 * caller's own root when null). The BFF scopes every response to the logged-in admin's subtree
 * (ADR-012).
 *
 * Node {@link selectedTenantId selection} is deliberately separate from the resource key: selecting
 * a node highlights it and drives the dependent views, but does not re-fetch — the whole subtree
 * (max three levels, small) is already loaded, so navigation is client-side over the adjacency list.
 */
@Injectable({ providedIn: 'root' })
export class Tenants {
  private readonly http = inject(HttpClient);

  /** Root of the loaded subtree; null = the caller's own root. Changing it re-runs the loader. */
  readonly viewRoot = signal<string | null>(null);

  /** The selected node — drives the breadcrumb highlight and dependent views; no re-fetch. */
  readonly selectedTenantId = signal<string | null>(null);

  readonly subtree = httpResource<TenantNode[]>(
    () => {
      const id = this.viewRoot();
      const params: Record<string, string> = id ? { tenantId: id } : {};
      return { url: '/api/subtree', params };
    },
    { defaultValue: [] },
  );

  /** Flat node list as loaded (adjacency via parentId). */
  readonly nodes = computed(() => this.subtree.value());

  private readonly byId = computed(() => new Map(this.nodes().map((n) => [n.id, n])));

  /** Children grouped by parent id, for the recursive tree rendering. */
  readonly childrenByParent = computed(() => {
    const map = new Map<string, TenantNode[]>();
    for (const node of this.nodes()) {
      if (node.parentId !== null) {
        (map.get(node.parentId) ?? map.set(node.parentId, []).get(node.parentId)!).push(node);
      }
    }
    return map;
  });

  /** Top-level nodes of the loaded subtree: no parent, or a parent outside the loaded set. */
  readonly roots = computed(() => {
    const ids = new Set(this.nodes().map((n) => n.id));
    return this.nodes().filter((n) => n.parentId === null || !ids.has(n.parentId));
  });

  /** Path from the loaded root down to the selected node (inclusive), for the breadcrumb. */
  readonly breadcrumb = computed<TenantNode[]>(() => {
    const selected = this.selectedTenantId();
    if (selected === null) {
      return [];
    }
    const map = this.byId();
    const path: TenantNode[] = [];
    let current = map.get(selected);
    while (current) {
      path.unshift(current);
      current = current.parentId !== null ? map.get(current.parentId) : undefined;
    }
    return path;
  });

  childrenOf(id: string): TenantNode[] {
    return this.childrenByParent().get(id) ?? [];
  }

  select(id: string | null): void {
    this.selectedTenantId.set(id);
  }

  /**
   * Creates a tenant via the BFF (#176b). Returns null on success (and reloads the subtree so the
   * new tenant appears), or a mapped {@link UiError} the form renders. The BFF enforces authorization
   * and relays Plans' ProblemDetails; the X-CSRF header is added by the global interceptor.
   */
  async create(request: CreateTenantRequest): Promise<UiError | null> {
    try {
      await firstValueFrom(this.http.post('/api/tenants', request));
      this.subtree.reload();
      return null;
    } catch (error) {
      const response = error as HttpErrorResponse;
      return toUiError(response.status, response.error as ProblemDetails | null);
    }
  }

  /**
   * Moves a tenant to a new parent via the BFF (#177). Returns null on success (and reloads the
   * subtree so the relocated tenant and its descendants re-render under the new parent), or a mapped
   * {@link UiError} the form renders. The BFF enforces authorization on both ends of the move (the
   * moved tenant and the target parent must each lie within the caller's subtree) and relays Plans'
   * ProblemDetails (depth/cycle/type); the X-CSRF header is added by the global interceptor.
   */
  async move(tenantId: string, request: MoveTenantRequest): Promise<UiError | null> {
    try {
      await firstValueFrom(this.http.patch(`/api/tenants/${tenantId}/parent`, request));
      this.subtree.reload();
      return null;
    } catch (error) {
      const response = error as HttpErrorResponse;
      return toUiError(response.status, response.error as ProblemDetails | null, moveTenantMessages);
    }
  }
}
