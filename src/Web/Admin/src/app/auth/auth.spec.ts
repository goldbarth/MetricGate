import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { Auth } from './auth';

describe('Auth', () => {
  let service: Auth;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(Auth);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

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
});
