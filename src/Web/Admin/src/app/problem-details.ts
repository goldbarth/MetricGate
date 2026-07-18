/** RFC 9457 problem document. The BFF relays Plans' ProblemDetails verbatim; `code` is the
 *  domain error code Plans attaches (e.g. `tenant.depth_exceeded`). */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  code?: string;
}

/** A backend error mapped to UI state: a form-level message and/or per-field messages. */
export interface UiError {
  formError?: string;
  fieldErrors?: {
    // Tenant fields (#176b/#177).
    name?: string;
    type?: string;
    parent?: string;
    // Plan-definition fields (#178).
    monthlyQuota?: string;
    rateLimitCapacity?: string;
    refillRatePerSecond?: string;
  };
}

/**
 * Operation-specific wording for the two cases where the message depends on what the caller was doing:
 * a 403 (authorization) and the generic fallback. The domain-code cases (depth/cycle/type) are shared
 * across tenant operations and worded once below.
 */
export interface UiErrorMessages {
  forbidden: string;
  fallback: string;
}

const createMessages: UiErrorMessages = {
  forbidden: 'You are not allowed to create a tenant here.',
  fallback: 'Could not create the tenant.',
};

/**
 * The 403 form-level error, shared across operations: prefer the backend's specific title (the BFF
 * distinguishes which end of an operation failed) and fall back to the operation-specific default.
 */
function forbiddenError(problem: ProblemDetails | null, messages: UiErrorMessages): UiError {
  return { formError: problem?.title ?? messages.forbidden };
}

/** The generic non-domain fallback form-level error, shared across operations. */
function fallbackError(problem: ProblemDetails | null, messages: UiErrorMessages): UiError {
  return { formError: problem?.detail ?? problem?.title ?? messages.fallback };
}

/**
 * Maps an HTTP status + ProblemDetails to comprehensible UI state, distinguishing form-level from
 * field-level errors (#176b). Depth/cycle are form-level; type/parent-type are field-level. The
 * shared domain-code mapping is reused across tenant operations; {@link messages} supplies the
 * operation-specific 403 and fallback wording (defaults to the create-tenant phrasing).
 */
export function toUiError(
  status: number,
  problem: ProblemDetails | null,
  messages: UiErrorMessages = createMessages,
): UiError {
  if (status === 403) {
    return forbiddenError(problem, messages);
  }

  const detail = problem?.detail;
  switch (problem?.code) {
    case 'tenant.depth_exceeded':
      return { formError: detail ?? 'Maximum hierarchy depth (3 levels) reached.' };
    case 'tenant.cycle':
      return { formError: detail ?? 'That parent would create a cycle.' };
    case 'tenant.invalid_type':
      return { fieldErrors: { type: detail ?? 'Unknown tenant type.' } };
    case 'tenant.invalid_parent_type':
      return { fieldErrors: { parent: detail ?? 'Invalid parent for this tenant type.' } };
    case 'tenant.parent_required':
      return { fieldErrors: { parent: detail ?? 'A parent tenant is required.' } };
  }

  if (status === 400) {
    return { fieldErrors: { parent: problem?.title ?? 'A parent tenant must be selected.' } };
  }

  if (status === 409) {
    return conflictError(problem);
  }

  return fallbackError(problem, messages);
}

/**
 * The 409 conflict form-level error, shared across operations: a concurrent change (e.g. a racing
 * reparent serialized by Plans) means the caller acted on stale state. Prefer the backend's detail,
 * else a defined "reload and retry" message rather than the generic fallback (#187).
 */
function conflictError(problem: ProblemDetails | null): UiError {
  return {
    formError:
      problem?.detail ??
      problem?.title ??
      'This changed since you loaded it — reload and try again.',
  };
}

/** Move-tenant wording for {@link toUiError} (#177). */
export const moveTenantMessages: UiErrorMessages = {
  forbidden: 'You are not allowed to move this tenant here.',
  fallback: 'Could not move the tenant.',
};

const createPlanMessages: UiErrorMessages = {
  forbidden: 'You are not allowed to create plan definitions.',
  fallback: 'Could not save the plan.',
};

/** Edit-plan wording for {@link toPlanUiError} (#178). */
export const editPlanMessages: UiErrorMessages = {
  forbidden: 'You are not allowed to edit plan definitions.',
  fallback: 'Could not save the plan.',
};

/** Assign-plan wording for {@link toPlanUiError} (#179). */
export const assignPlanMessages: UiErrorMessages = {
  forbidden: 'You are not allowed to assign a plan to this tenant.',
  fallback: 'Could not assign the plan.',
};

/**
 * Maps an HTTP status + ProblemDetails to UI state for plan-definition create/edit (#178). Mirrors
 * {@link toUiError} for tenants but over the plan domain codes: the limit-validation errors are
 * surfaced as per-field messages on the offending limit, so the form can mark the exact field. As
 * with tenants, {@link messages} supplies the operation-specific 403 and fallback wording (defaults
 * to the create-plan phrasing).
 */
export function toPlanUiError(
  status: number,
  problem: ProblemDetails | null,
  messages: UiErrorMessages = createPlanMessages,
): UiError {
  if (status === 403) {
    return forbiddenError(problem, messages);
  }

  const detail = problem?.detail;
  switch (problem?.code) {
    case 'plan.invalid_quota':
      return {
        fieldErrors: { monthlyQuota: detail ?? 'Monthly quota must be greater than zero.' },
      };
    case 'plan.invalid_capacity':
      return {
        fieldErrors: {
          rateLimitCapacity: detail ?? 'Rate-limit capacity must be greater than zero.',
        },
      };
    case 'plan.invalid_refill_rate':
      return {
        fieldErrors: { refillRatePerSecond: detail ?? 'Refill rate must be greater than zero.' },
      };
    case 'plan.exceeds_parent_limit':
      // The per-tenant ceiling check (#179): a hard limit, surfaced as a form-level error distinct from
      // the non-blocking overbooking warning (#180).
      return { formError: detail ?? "Plan limits exceed the parent tenant's plan limits." };
  }

  if (status === 409) {
    return conflictError(problem);
  }

  return fallbackError(problem, messages);
}
