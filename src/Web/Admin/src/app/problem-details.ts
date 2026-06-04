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
 * Maps an HTTP status + ProblemDetails to comprehensible UI state, distinguishing form-level from
 * field-level errors (#176b). Depth/cycle are form-level; type/parent-type are field-level.
 */
export function toUiError(status: number, problem: ProblemDetails | null): UiError {
  if (status === 403) {
    return { formError: 'You are not allowed to create a tenant here.' };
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

  return { formError: detail ?? problem?.title ?? 'Could not create the tenant.' };
}
