import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { csrfInterceptor } from './csrf.interceptor';

describe('csrfInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([csrfInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('attaches X-CSRF: 1 to GET requests', () => {
    http.get('/bff/user').subscribe();
    expect(httpMock.expectOne('/bff/user').request.headers.get('X-CSRF')).toBe('1');
  });

  it('attaches X-CSRF: 1 to mutating requests', () => {
    http.post('/api/tenants', {}).subscribe();
    expect(httpMock.expectOne('/api/tenants').request.headers.get('X-CSRF')).toBe('1');
  });
});
