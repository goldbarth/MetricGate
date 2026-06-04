import { TestBed } from '@angular/core/testing';
import { CanActivateFn, RouterStateSnapshot } from '@angular/router';

import { authGuard } from './auth-guard';
import { Auth } from './auth';

describe('authGuard', () => {
  const executeGuard: CanActivateFn = (...params) =>
    TestBed.runInInjectionContext(() => authGuard(...params));

  function configure(authenticated: boolean) {
    TestBed.configureTestingModule({
      providers: [{ provide: Auth, useValue: { ensureLoaded: async () => authenticated } }],
    });
  }

  const stateFor = (url: string) => ({ url }) as RouterStateSnapshot;

  let assign: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    // jsdom's window.location is non-configurable, so spyOn cannot redefine assign; replace
    // the whole location global for the duration of the test instead.
    assign = vi.fn();
    vi.stubGlobal('location', { assign });
  });

  afterEach(() => vi.unstubAllGlobals());

  it('allows navigation when a session exists', async () => {
    configure(true);

    const result = await executeGuard({} as never, stateFor('/'));

    expect(result).toBe(true);
    expect(assign).not.toHaveBeenCalled();
  });

  it('redirects to BFF login (preserving returnUrl) when there is no session', async () => {
    configure(false);

    const result = await executeGuard({} as never, stateFor('/tenants/123'));

    expect(result).toBe(false);
    expect(assign).toHaveBeenCalledWith('/bff/login?returnUrl=%2Ftenants%2F123');
  });
});
