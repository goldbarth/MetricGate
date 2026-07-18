import { assignPlanMessages, toPlanUiError, toUiError } from './problem-details';

describe('toUiError', () => {
  it('maps 403 to a form-level authorization message', () => {
    expect(toUiError(403, null).formError).toContain('not allowed');
  });

  it('prefers the backend 403 title over the default (so per-end move messages surface)', () => {
    const ui = toUiError(403, { title: 'You are not allowed to move a tenant under this parent.' });
    expect(ui.formError).toBe('You are not allowed to move a tenant under this parent.');
  });

  it('maps depth_exceeded and cycle to form-level errors', () => {
    expect(toUiError(422, { code: 'tenant.depth_exceeded' }).formError).toBeTruthy();
    expect(toUiError(422, { code: 'tenant.cycle' }).formError).toBeTruthy();
  });

  it('maps invalid_type to a field error on type', () => {
    const ui = toUiError(422, { code: 'tenant.invalid_type', detail: 'Unknown tenant type.' });
    expect(ui.fieldErrors?.type).toBe('Unknown tenant type.');
    expect(ui.formError).toBeUndefined();
  });

  it('maps invalid_parent_type and parent_required to a field error on parent', () => {
    expect(toUiError(422, { code: 'tenant.invalid_parent_type' }).fieldErrors?.parent).toBeTruthy();
    expect(toUiError(422, { code: 'tenant.parent_required' }).fieldErrors?.parent).toBeTruthy();
  });

  it('maps a 400 to a parent field error', () => {
    expect(
      toUiError(400, { title: 'A parent tenant must be selected.' }).fieldErrors?.parent,
    ).toBeTruthy();
  });

  it('falls back to a form-level message for unknown problems', () => {
    expect(toUiError(500, { detail: 'boom' }).formError).toBe('boom');
  });

  // ── Error-path coverage: every status yields a defined UI state, never a silent failure (#187) ──

  it('maps a 409 conflict to a reload-and-retry form message', () => {
    expect(toUiError(409, null).formError).toContain('reload');
  });

  it('prefers the backend detail on a 409 conflict', () => {
    expect(toUiError(409, { detail: 'A concurrent move won.' }).formError).toBe(
      'A concurrent move won.',
    );
  });

  it('maps a 401 to a defined (non-empty) form message', () => {
    // In the app a 401 is intercepted into a re-login; if it ever reaches the mapper it must still
    // produce a message rather than an empty state.
    expect(toUiError(401, null).formError).toBeTruthy();
  });

  it('maps a backend-down transport failure (status 0) to a defined form message', () => {
    expect(toUiError(0, null).formError).toBeTruthy();
  });
});

describe('toPlanUiError', () => {
  it('maps 403 to a form-level authorization message', () => {
    expect(toPlanUiError(403, null, assignPlanMessages).formError).toContain('not allowed');
  });

  it('maps limit-validation codes to per-field errors', () => {
    expect(
      toPlanUiError(422, { code: 'plan.invalid_quota' }).fieldErrors?.monthlyQuota,
    ).toBeTruthy();
    expect(
      toPlanUiError(422, { code: 'plan.invalid_capacity' }).fieldErrors?.rateLimitCapacity,
    ).toBeTruthy();
    expect(
      toPlanUiError(422, { code: 'plan.invalid_refill_rate' }).fieldErrors?.refillRatePerSecond,
    ).toBeTruthy();
  });

  it('maps the ceiling violation to a form-level error', () => {
    expect(toPlanUiError(422, { code: 'plan.exceeds_parent_limit' }).formError).toBeTruthy();
  });

  it('maps a 409 conflict to a reload-and-retry form message', () => {
    expect(toPlanUiError(409, null).formError).toContain('reload');
  });

  it('falls back to a defined form message for unknown problems and backend-down', () => {
    expect(toPlanUiError(500, { detail: 'boom' }).formError).toBe('boom');
    expect(toPlanUiError(0, null).formError).toBeTruthy();
  });
});
