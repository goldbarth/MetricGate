import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PlanAssign } from './plan-assign';
import { Plans } from '../plans';
import { Plan } from '../plan';
import { Tenants } from '../../tenants/tenants';
import { TenantNode } from '../../tenants/tenant';

const target: TenantNode = {
  id: 't1',
  name: 'Acme',
  type: 'Customer',
  parentId: 'r1',
  createdAt: '2026-01-01T00:00:00Z',
};

const otherTarget: TenantNode = {
  id: 't2',
  name: 'Globex',
  type: 'Customer',
  parentId: 'r1',
  createdAt: '2026-01-01T00:00:00Z',
};

const plan: Plan = {
  id: 'p1',
  ownerTenantId: 't1',
  name: 'Gold',
  monthlyQuota: 1000,
  rateLimitCapacity: 10,
  refillRatePerSecond: 2,
};

describe('PlanAssign', () => {
  let assign: ReturnType<typeof vi.fn>;
  let selectedTenantId: ReturnType<typeof signal<string | null>>;

  function setup() {
    assign = vi.fn();
    selectedTenantId = signal<string | null>('t1');
    const fakePlans = { plans: { value: () => [plan] }, assign };
    const fakeTenants = { selectedTenantId, nodes: () => [target, otherTarget] };
    TestBed.configureTestingModule({
      imports: [PlanAssign],
      providers: [
        { provide: Plans, useValue: fakePlans as unknown as Plans },
        { provide: Tenants, useValue: fakeTenants as unknown as Tenants },
      ],
    });
    return TestBed.createComponent(PlanAssign);
  }

  function selectPlan(el: HTMLElement, value: string) {
    const select = el.querySelector('select')!;
    select.value = value;
    select.dispatchEvent(new Event('change'));
  }

  it('assigns the selected plan to the selected tenant', async () => {
    const fixture = setup();
    assign.mockResolvedValue({ kind: 'success', assignment: { planId: 'p1', validFrom: 'now', warning: null } });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    selectPlan(el, 'p1');
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(assign).toHaveBeenCalledWith('t1', 'p1');
  });

  it('shows a success notice with the assigned plan name', async () => {
    const fixture = setup();
    assign.mockResolvedValue({ kind: 'success', assignment: { planId: 'p1', validFrom: 'now', warning: null } });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    selectPlan(el, 'p1');
    fixture.detectChanges();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();

    const status = el.querySelector('[role="status"]');
    expect(status?.textContent).toContain('Gold');
  });

  it('renders an overbooking warning as a non-blocking notice, not an error (#180)', async () => {
    const fixture = setup();
    assign.mockResolvedValue({
      kind: 'success',
      assignment: { planId: 'p1', validFrom: 'now', warning: 'Aggregate sibling plan limits exceed the parent plan limits.' },
    });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    selectPlan(el, 'p1');
    fixture.detectChanges();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();

    // Success state is shown, the warning rides as a distinct non-blocking notice, and nothing is an error.
    expect(el.querySelectorAll('[role="status"]').length).toBeGreaterThanOrEqual(2); // success line + warning
    expect(el.querySelector('.warning')?.textContent).toContain('exceed');
    expect(el.querySelector('[role="alert"]')).toBeNull();
  });

  it('surfaces a ceiling violation as a form-level error', async () => {
    const fixture = setup();
    assign.mockResolvedValue({
      kind: 'error',
      error: { formError: "Plan limits exceed the parent tenant's plan limits." },
    });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    selectPlan(el, 'p1');
    fixture.detectChanges();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();

    const alert = el.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('exceed');
  });

  it('clears a shown assignment when the selected tenant changes', async () => {
    const fixture = setup();
    assign.mockResolvedValue({ kind: 'success', assignment: { planId: 'p1', validFrom: 'now', warning: null } });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    selectPlan(el, 'p1');
    fixture.detectChanges();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('[role="status"]')).not.toBeNull();

    selectedTenantId.set('t2');
    fixture.detectChanges();

    expect(el.querySelector('[role="status"]')).toBeNull();
  });
});
