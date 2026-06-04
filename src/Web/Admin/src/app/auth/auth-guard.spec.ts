import { TestBed } from '@angular/core/testing';
import { CanActivateFn, RouterStateSnapshot } from '@angular/router';

import { authGuard } from './auth-guard';
import { Auth } from './auth';

describe('authGuard', () => {
  const executeGuard: CanActivateFn = (...params) =>
    TestBed.runInInjectionContext(() => authGuard(...params));

  let login: ReturnType<typeof vi.fn>;

  function configure(authenticated: boolean) {
    login = vi.fn();
    TestBed.configureTestingModule({
      providers: [{ provide: Auth, useValue: { ensureLoaded: async () => authenticated, login } }],
    });
  }

  const stateFor = (url: string) => ({ url }) as RouterStateSnapshot;

  it('allows navigation when a session exists', async () => {
    configure(true);

    const result = await executeGuard({} as never, stateFor('/'));

    expect(result).toBe(true);
    expect(login).not.toHaveBeenCalled();
  });

  it('starts BFF login (preserving the attempted URL) when there is no session', async () => {
    configure(false);

    const result = await executeGuard({} as never, stateFor('/tenants/123'));

    expect(result).toBe(false);
    expect(login).toHaveBeenCalledWith('/tenants/123');
  });
});
