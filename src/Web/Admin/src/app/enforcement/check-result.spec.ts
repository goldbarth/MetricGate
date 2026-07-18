import { denyReasonLabel, toCheckErrorMessage } from './check-result';

describe('toCheckErrorMessage', () => {
  // Each failure status the demo check edge can return maps to a defined, distinct message (#187).
  it('maps 503 to a demo-unavailable message', () => {
    expect(toCheckErrorMessage(503)).toContain('not available');
  });

  it('maps 502 to an enforcement-unreachable message', () => {
    expect(toCheckErrorMessage(502)).toContain('enforcement service');
  });

  it('maps 401 to a session-expired message', () => {
    expect(toCheckErrorMessage(401)).toContain('session');
  });

  it('maps a transport failure (status 0) to a could-not-reach message', () => {
    expect(toCheckErrorMessage(0)).toContain('reach');
  });

  it('falls back to a defined message for any other status', () => {
    expect(toCheckErrorMessage(500)).toBeTruthy();
  });
});

describe('denyReasonLabel', () => {
  it('gives human wording for each backend deny reason', () => {
    expect(denyReasonLabel('unknown_key')).toBe('Unknown API key');
    expect(denyReasonLabel('revoked_key')).toBe('API key revoked');
    expect(denyReasonLabel('quota_exceeded')).toBe('Monthly quota exhausted');
    expect(denyReasonLabel('rate_limited')).toBe('Rate limit exceeded');
  });

  it('falls back to the raw code rather than an empty label', () => {
    expect(denyReasonLabel('some_new_reason')).toBe('some_new_reason');
    expect(denyReasonLabel(null)).toBe('Denied');
  });
});
