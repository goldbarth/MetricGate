import { toUiError } from './problem-details';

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
    expect(toUiError(400, { title: 'A parent tenant must be selected.' }).fieldErrors?.parent).toBeTruthy();
  });

  it('falls back to a form-level message for unknown problems', () => {
    expect(toUiError(500, { detail: 'boom' }).formError).toBe('boom');
  });
});
