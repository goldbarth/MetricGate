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

    const req = httpMock.expectOne(
      (r) => r.url === '/api/subtree' && r.params.get('tenantId') === 'branch',
    );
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

  // ── Mutation error paths: every failure resolves to a defined UiError, never a rejected promise (#187) ──

  async function createExpectingError(
    flush: (req: ReturnType<HttpTestingController['expectOne']>) => void,
  ) {
    await loadSubtree([node('root', null)]); // settle the initial subtree load first
    const pending = service.create({ name: 'Acme', type: 'Customer', parentId: 'root' });
    flush(httpMock.expectOne('/api/tenants'));
    return pending;
  }

  it('maps a 403 on create to a form-level authorization error', async () => {
    const ui = await createExpectingError((req) =>
      req.flush(
        { title: 'You are not allowed to create a tenant here.' },
        { status: 403, statusText: 'Forbidden' },
      ),
    );
    expect(ui?.formError).toContain('not allowed');
  });

  it('maps a 422 domain code on create to a field error', async () => {
    const ui = await createExpectingError((req) =>
      req.flush(
        { code: 'tenant.invalid_type', detail: 'Unknown tenant type.' },
        { status: 422, statusText: 'Unprocessable' },
      ),
    );
    expect(ui?.fieldErrors?.type).toBe('Unknown tenant type.');
  });

  it('maps a 409 conflict on create to a defined form error', async () => {
    const ui = await createExpectingError((req) =>
      req.flush({ detail: 'A concurrent change won.' }, { status: 409, statusText: 'Conflict' }),
    );
    expect(ui?.formError).toBe('A concurrent change won.');
  });

  it('maps a backend-down failure on create to a defined form error (no silent failure)', async () => {
    const ui = await createExpectingError((req) => req.error(new ProgressEvent('error')));
    expect(ui?.formError).toBeTruthy();
  });

  it('maps a move failure to a defined UiError without rejecting', async () => {
    await loadSubtree([node('root', null), node('child', 'root')]);
    const pending = service.move('child', { newParentId: 'root' });
    httpMock
      .expectOne('/api/tenants/child/parent')
      .flush(
        { code: 'tenant.cycle', detail: 'That parent would create a cycle.' },
        { status: 422, statusText: 'Unprocessable' },
      );
    const ui = await pending;
    expect(ui?.formError).toContain('cycle');
  });
});
