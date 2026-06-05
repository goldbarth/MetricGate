import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PlanInheritance } from './plan-inheritance';
import { EffectivePlans } from '../effective-plans';
import { EffectivePlan } from '../effective-plan';
import { Tenants } from '../../tenants/tenants';
import { TenantNode } from '../../tenants/tenant';

const child: TenantNode = {
  id: 'c1',
  name: 'Child',
  type: 'Customer',
  parentId: 'r1',
  createdAt: '2026-01-01T00:00:00Z',
};

const root: TenantNode = {
  id: 'r1',
  name: 'Root',
  type: 'Reseller',
  parentId: null,
  createdAt: '2026-01-01T00:00:00Z',
};

const childPlan: EffectivePlan = {
  planId: 'p1',
  name: 'Gold',
  monthlyQuota: 500,
  rateLimitCapacity: 5,
  refillRatePerSecond: 1,
};

const parentPlan: EffectivePlan = {
  planId: 'p0',
  name: 'Platinum',
  monthlyQuota: 1000,
  rateLimitCapacity: 10,
  refillRatePerSecond: 2,
};

describe('PlanInheritance', () => {
  let selectedTenantId: ReturnType<typeof signal<string | null>>;
  let planMap: Record<string, EffectivePlan | null>;

  function setup() {
    selectedTenantId = signal<string | null>('c1');
    planMap = { c1: childPlan, r1: parentPlan };
    const fakeEffectivePlans = {
      entries: { isLoading: () => false, error: () => undefined },
      planFor: (id: string) => planMap[id] ?? null,
    };
    const fakeTenants = { selectedTenantId, nodes: () => [child, root] };
    TestBed.configureTestingModule({
      imports: [PlanInheritance],
      providers: [
        { provide: EffectivePlans, useValue: fakeEffectivePlans as unknown as EffectivePlans },
        { provide: Tenants, useValue: fakeTenants as unknown as Tenants },
      ],
    });
    return TestBed.createComponent(PlanInheritance);
  }

  it("shows the tenant's own effective plan and limits", () => {
    const fixture = setup();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Gold');
    expect(el.querySelector('td.own')?.textContent).toContain('500');
  });

  it('shows the parent plan as the inherited ceiling, distinct from own', () => {
    const fixture = setup();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const inheritedCells = Array.from(el.querySelectorAll('td.inherited')).map((c) => c.textContent?.trim());
    expect(inheritedCells).toContain('1000'); // parent ceiling for monthly quota
    // Own and inherited are rendered in distinct, separately-styled columns.
    expect(el.querySelector('td.own')).not.toBeNull();
    expect(el.querySelector('td.inherited')).not.toBeNull();
  });

  it('shows "no plan assigned" when the tenant has no own effective plan (no inheritance)', () => {
    const fixture = setup();
    planMap = { c1: null, r1: parentPlan };
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('no plan assigned');
    // The own limit cells fall back to em-dash, not the parent's inherited values.
    expect(el.querySelector('td.own')?.textContent).toContain('—');
  });
});
