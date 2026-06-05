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
  fieldErrors?: { name?: string; type?: string; parent?: string };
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
    // Prefer the backend's specific 403 title when present — the BFF distinguishes which end of an
    // operation failed (e.g. the moved tenant vs the target parent) — and fall back to the
    // operation-specific default otherwise.
    return { formError: problem?.title ?? messages.forbidden };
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

  return { formError: detail ?? problem?.title ?? messages.fallback };
}

/** Move-tenant wording for {@link toUiError} (#177). */
export const moveTenantMessages: UiErrorMessages = {
  forbidden: 'You are not allowed to move this tenant here.',
  fallback: 'Could not move the tenant.',
};
