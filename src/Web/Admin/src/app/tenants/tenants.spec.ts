import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { Tenants } from './tenants';
import { TenantNode } from './tenant';

const node = (id: string, parentId: string | null, name = id): TenantNode => ({
  id,
  name,
  type: 'Tenant',
  parentId,
  createdAt: '2026-01-01T00:00:00Z',
});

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

  // Loads the caller subtree once and shapes it into roots + adjacency.
  async function loadSubtree(nodes: TenantNode[]) {
    await TestBed.tick();
    httpMock.expectOne('/api/subtree').flush(nodes);
    await TestBed.tick();
  }

  it('loads the caller subtree when no view root is set', async () => {
    await loadSubtree([node('root', null), node('child', 'root')]);

    expect(service.roots().map((n) => n.id)).toEqual(['root']);
    expect(service.childrenOf('root').map((n) => n.id)).toEqual(['child']);
  });

  it('treats a node whose parent is outside the loaded set as a root', async () => {
    // Caller is a reseller: their own node has a parent that is not part of their subtree.
    await loadSubtree([node('reseller', 'unloaded-root'), node('customer', 'reseller')]);

    expect(service.roots().map((n) => n.id)).toEqual(['reseller']);
  });

  it('re-fetches when the view root changes', async () => {
    await loadSubtree([node('root', null)]);

    service.viewRoot.set('branch');
    await TestBed.tick();

    const req = httpMock.expectOne((r) => r.url === '/api/subtree' && r.params.get('tenantId') === 'branch');
    req.flush([node('branch', 'root')]);
    expect(req.request.params.get('tenantId')).toBe('branch');
  });

  it('selection does not re-fetch and yields the breadcrumb path', async () => {
    await loadSubtree([node('root', null), node('mid', 'root'), node('leaf', 'mid')]);

    service.select('leaf');

    expect(service.selectedTenantId()).toBe('leaf');
    expect(service.breadcrumb().map((n) => n.id)).toEqual(['root', 'mid', 'leaf']);
    // No further request was issued by selection; afterEach verify() confirms it.
  });
});
