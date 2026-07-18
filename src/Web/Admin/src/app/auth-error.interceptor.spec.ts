import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { firstValueFrom } from 'rxjs';

import { authErrorInterceptor } from './auth-error.interceptor';
import { Auth } from './auth/auth';

describe('authErrorInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let login: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    login = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authErrorInterceptor])),
        provideHttpClientTesting(),
        { provide: Auth, useValue: { login } as unknown as Auth },
      ],
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  async function request(url: string, status: number) {
    const pending = firstValueFrom(http.get(url));
    httpMock.expectOne(url).flush('', { status, statusText: 'error' });
    return pending;
  }

  it('re-initiates login on a 401 from an API call', async () => {
    await expect(request('/api/subtree', 401)).rejects.toBeTruthy();
    expect(login).toHaveBeenCalledOnce();
  });

  it('does not redirect on the /bff/user probe (Auth owns the cold start)', async () => {
    await expect(request('/bff/user', 401)).rejects.toBeTruthy();
    expect(login).not.toHaveBeenCalled();
  });

  it('passes a non-401 error through without redirecting', async () => {
    await expect(request('/api/subtree', 403)).rejects.toBeTruthy();
    expect(login).not.toHaveBeenCalled();
  });

  it('re-throws the error so callers still handle it (no silent swallow)', async () => {
    await expect(request('/api/subtree', 409)).rejects.toMatchObject({ status: 409 });
    expect(login).not.toHaveBeenCalled();
  });
});
