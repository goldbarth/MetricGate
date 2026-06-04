import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { Tenants } from './tenants';

describe('Tenants', () => {
  let service: Tenants;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(Tenants);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('loads the caller subtree when nothing is selected', async () => {
    await TestBed.tick();

    httpMock
      .expectOne('/api/subtree')
      .flush([{ id: 't1', name: 'Root', type: 'Root', parentId: null, createdAt: '2026-01-01T00:00:00Z' }]);
    await TestBed.tick();

    expect(service.subtree.value().map((n) => n.id)).toEqual(['t1']);
  });

  it('re-fetches rooted at the selected tenant when the selection changes', async () => {
    await TestBed.tick();
    httpMock.expectOne('/api/subtree').flush([]);

    service.select('t2');
    await TestBed.tick();

    const req = httpMock.expectOne((r) => r.url === '/api/subtree' && r.params.get('tenantId') === 't2');
    req.flush([]);
    expect(req.request.params.get('tenantId')).toBe('t2');
  });
});
