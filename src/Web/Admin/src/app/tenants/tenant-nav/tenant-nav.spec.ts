import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { TenantNav } from './tenant-nav';
import { Tenants } from '../tenants';
import { TenantNode } from '../tenant';

const node = (id: string, parentId: string | null, name = id, type = 'Tenant'): TenantNode => ({
  id,
  name,
  type,
  parentId,
  createdAt: '2026-01-01T00:00:00Z',
});

describe('TenantNav', () => {
  const nodes = [node('root', null, 'Root', 'Root'), node('child', 'root', 'Child', 'Reseller')];
  const selected = signal<string | null>(null);

  // Deterministic stand-in for Tenants: fixed adjacency, real selection signal for reactivity.
  const fakeTenants = {
    subtree: { isLoading: () => false, error: () => undefined },
    selectedTenantId: selected,
    breadcrumb: () => [],
    nodes: () => nodes,
    roots: () => nodes.filter((n) => n.parentId === null),
    childrenOf: (id: string) => nodes.filter((n) => n.parentId === id),
    select: (id: string | null) => selected.set(id),
  };

  beforeEach(() => {
    selected.set(null);
    TestBed.configureTestingModule({
      imports: [TenantNav],
      providers: [{ provide: Tenants, useValue: fakeTenants as unknown as Tenants }],
    });
  });

  it('renders the hierarchy from the adjacency list (nested)', () => {
    const fixture = TestBed.createComponent(TenantNav);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Root');
    expect(el.textContent).toContain('Child');
    // The child sits in a nested <ul> under its parent's <li> — adjacency reflected as nesting.
    expect(el.querySelector('li ul')).toBeTruthy();
  });

  it('marks the selected node with aria-current reactively', () => {
    const fixture = TestBed.createComponent(TenantNav);
    fixture.detectChanges();

    fakeTenants.select('child');
    fixture.detectChanges();

    const current = (fixture.nativeElement as HTMLElement).querySelector('[aria-current="true"]');
    expect(current?.textContent).toContain('Child');
  });
});
