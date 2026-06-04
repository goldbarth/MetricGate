import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { Auth } from './auth';

describe('Auth', () => {
  let service: Auth;
  let httpMock: HttpTestingController;
  let assign: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(Auth);
    httpMock = TestBed.inject(HttpTestingController);
    // jsdom's window.location is non-configurable; replace it for navigation assertions.
    assign = vi.fn();
    vi.stubGlobal('location', { assign });
  });

  afterEach(() => {
    httpMock.verify();
    vi.unstubAllGlobals();
  });

  it('should be created', () => {
    expect(service).toBeTruthy();
  });

  it('marks the session authenticated and exposes a name on 200', async () => {
    const promise = service.ensureLoaded();

    const req = httpMock.expectOne('/bff/user');
    expect(req.request.headers.get('X-CSRF')).toBe('1');
    req.flush([
      { type: 'preferred_username', value: 'alice' },
      { type: 'sub', value: 'abc-123' },
    ]);

    expect(await promise).toBe(true);
    expect(service.isAuthenticated()).toBe(true);
    expect(service.name()).toBe('alice');
  });

  it('treats a 401 as unauthenticated', async () => {
    const promise = service.ensureLoaded();

    httpMock.expectOne('/bff/user').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await promise).toBe(false);
    expect(service.isAuthenticated()).toBe(false);
    expect(service.name()).toBeNull();
  });

  it('loads the session only once across callers', async () => {
    const first = service.ensureLoaded();
    const second = service.ensureLoaded();

    httpMock.expectOne('/bff/user').flush([{ type: 'name', value: 'bob' }]);

    await Promise.all([first, second]);
    expect(service.name()).toBe('bob');
    // expectOne above already asserts a single outstanding request; verify() in afterEach confirms no more.
  });

  it('login navigates to the BFF login with an encoded returnUrl', () => {
    service.login('/tenants/123');
    expect(assign).toHaveBeenCalledWith('/bff/login?returnUrl=%2Ftenants%2F123');
  });

  it('login defaults the returnUrl to the root', () => {
    service.login();
    expect(assign).toHaveBeenCalledWith('/bff/login?returnUrl=%2F');
  });

  it('logout navigates to the session-bound bff:logout_url claim', async () => {
    const promise = service.ensureLoaded();
    httpMock
      .expectOne('/bff/user')
      .flush([{ type: 'bff:logout_url', value: '/bff/logout?sid=xyz' }]);
    await promise;

    service.logout();
    expect(assign).toHaveBeenCalledWith('/bff/logout?sid=xyz');
  });

  it('logout does nothing without a session', () => {
    service.logout();
    expect(assign).not.toHaveBeenCalled();
  });
});
