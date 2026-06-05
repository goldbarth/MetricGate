import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpErrorResponse, httpResource } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

import { Plan } from './plan';
import { Tenants } from '../tenants/tenants';
import { editPlanMessages, ProblemDetails, toPlanUiError, UiError } from '../problem-details';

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
}
