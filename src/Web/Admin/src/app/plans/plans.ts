import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpErrorResponse, httpResource } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

import { Plan } from './plan';
import { Tenants } from '../tenants/tenants';
import {
  assignPlanMessages,
  editPlanMessages,
  ProblemDetails,
  toPlanUiError,
  UiError,
} from '../problem-details';

/** A create-plan request submitted to the BFF (`POST /api/plans`). */
export interface CreatePlanRequest {
  ownerTenantId: string;
  name: string;
  monthlyQuota: number;
  rateLimitCapacity: number;
  refillRatePerSecond: number;
}

/** An edit-plan request submitted to the BFF (`PATCH /api/plans/{id}`) — limits only. */
export interface UpdatePlanRequest {
  monthlyQuota: number;
  rateLimitCapacity: number;
  refillRatePerSecond: number;
}

/** The BFF's response to a successful plan assignment (`POST /api/tenants/{id}/plan`). */
export interface AssignPlanResponse {
  assignmentId: string;
  tenantId: string;
  planId: string;
  validFrom: string;
  /** Non-blocking aggregate-overbooking notice (banking model); null when within limits. Rendered in #180. */
  warning: string | null;
}

/**
 * The outcome of an assignment: either the successful assignment (carrying the optional overbooking
 * warning, for #180) or a mapped error. A discriminated result rather than the `UiError | null` of the
 * other mutations, because an assignment's success carries data the caller needs.
 */
export type AssignResult =
  | { kind: 'success'; assignment: AssignPlanResponse }
  | { kind: 'error'; error: UiError };

/**
 * Plan-definition state for the admin slice (#178), signal-first per src/Bff/CLAUDE.md.
 *
 * The plan list is an httpResource keyed on the currently selected tenant ({@link Tenants.selectedTenantId}):
 * the loader re-runs whenever the selection changes and fetches the plans owned by that tenant. With no
 * tenant selected the loader stays idle (no request). The BFF scopes the read to the caller's subtree
 * (ADR-012). Create/edit are root-admin only at the BFF; this service surfaces the relayed Plans
 * ProblemDetails as a {@link UiError} the form renders.
 */
@Injectable({ providedIn: 'root' })
export class Plans {
  private readonly http = inject(HttpClient);
  private readonly tenants = inject(Tenants);

  readonly plans = httpResource<Plan[]>(
    () => {
      const ownerId = this.tenants.selectedTenantId();
      return ownerId ? { url: '/api/plans', params: { ownerId } } : undefined;
    },
    { defaultValue: [] },
  );

  /**
   * Creates a plan definition via the BFF (#178). Returns null on success (and reloads the list so the
   * new plan appears), or a mapped {@link UiError} the form renders. The X-CSRF header is added by the
   * global interceptor.
   */
  async create(request: CreatePlanRequest): Promise<UiError | null> {
    try {
      await firstValueFrom(this.http.post('/api/plans', request));
      this.plans.reload();
      return null;
    } catch (error) {
      const response = error as HttpErrorResponse;
      return toPlanUiError(response.status, response.error as ProblemDetails | null);
    }
  }

  /**
   * Updates a plan definition's limits via the BFF (#178). Returns null on success (and reloads the
   * list so the changed limits appear), or a mapped {@link UiError} the form renders.
   */
  async update(planId: string, request: UpdatePlanRequest): Promise<UiError | null> {
    try {
      await firstValueFrom(this.http.patch(`/api/plans/${planId}`, request));
      this.plans.reload();
      return null;
    } catch (error) {
      const response = error as HttpErrorResponse;
      return toPlanUiError(response.status, response.error as ProblemDetails | null, editPlanMessages);
    }
  }

  /**
   * Assigns a plan to a tenant via the BFF (#179). The BFF authorizes first (the target tenant must lie
   * within the caller's subtree, ADR-012); on success Plans applies the per-tenant ceiling check and
   * either succeeds (with an optional overbooking warning) or rejects with a ceiling ProblemDetails,
   * which is surfaced as a form-level error. The X-CSRF header is added by the global interceptor.
   */
  async assign(tenantId: string, planId: string): Promise<AssignResult> {
    try {
      const assignment = await firstValueFrom(
        this.http.post<AssignPlanResponse>(`/api/tenants/${tenantId}/plan`, { planId }),
      );
      return { kind: 'success', assignment };
    } catch (error) {
      const response = error as HttpErrorResponse;
      const uiError = toPlanUiError(response.status, response.error as ProblemDetails | null, assignPlanMessages);
      return { kind: 'error', error: uiError };
    }
  }
}
