import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { PlanForm } from './plan-form';
import { Plans } from '../plans';
import { Plan } from '../plan';
import { Tenants } from '../../tenants/tenants';

const plan: Plan = {
  id: 'p1',
  ownerTenantId: 't1',
  name: 'Gold',
  monthlyQuota: 1000,
  rateLimitCapacity: 10,
  refillRatePerSecond: 2,
};

describe('PlanForm', () => {
  let create: ReturnType<typeof vi.fn>;
  let update: ReturnType<typeof vi.fn>;
  let selectedTenantId: ReturnType<typeof signal<string | null>>;

  function setup() {
    create = vi.fn();
    update = vi.fn();
    selectedTenantId = signal<string | null>('t1');
    const fakePlans = {
      plans: { isLoading: () => false, error: () => undefined, value: () => [plan] },
      create,
      update,
    };
    const fakeTenants = { selectedTenantId };
    TestBed.configureTestingModule({
      imports: [PlanForm],
      providers: [
        { provide: Plans, useValue: fakePlans as unknown as Plans },
        { provide: Tenants, useValue: fakeTenants as unknown as Tenants },
      ],
    });
    return TestBed.createComponent(PlanForm);
  }

  function setInput(el: HTMLElement, index: number, value: string) {
    const input = el.querySelectorAll('input')[index] as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  it('creates a plan owned by the selected tenant with the entered limits', async () => {
    const fixture = setup();
    create.mockResolvedValue(null);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    setInput(el, 0, 'Silver'); // name
    setInput(el, 1, '5000'); // monthly quota
    setInput(el, 2, '20'); // rate-limit capacity
    setInput(el, 3, '3'); // refill rate
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(create).toHaveBeenCalledWith({
      ownerTenantId: 't1',
      name: 'Silver',
      monthlyQuota: 5000,
      rateLimitCapacity: 20,
      refillRatePerSecond: 3,
    });
  });

  it('edits an existing plan with limits only', async () => {
    const fixture = setup();
    update.mockResolvedValue(null);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    el.querySelector('li button')!.dispatchEvent(new Event('click')); // Edit
    fixture.detectChanges();

    // In edit mode the inputs are the three limits (name is shown read-only, no text input).
    setInput(el, 0, '8000'); // monthly quota
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(update).toHaveBeenCalledWith('p1', {
      monthlyQuota: 8000,
      rateLimitCapacity: 10,
      refillRatePerSecond: 2,
    });
  });

  it('surfaces a field-level validation error from the backend', async () => {
    const fixture = setup();
    create.mockResolvedValue({ fieldErrors: { monthlyQuota: 'Monthly quota must be greater than zero.' } });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    setInput(el, 0, 'Bronze');
    fixture.detectChanges();

    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();

    const alert = el.querySelector('small[role="alert"]');
    expect(alert?.textContent).toContain('greater than zero');
  });

  it('leaves edit mode when the selected tenant changes', async () => {
    const fixture = setup();
    update.mockResolvedValue(null);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    el.querySelector('li button')!.dispatchEvent(new Event('click')); // enter edit mode
    fixture.detectChanges();
    expect(el.querySelector('h4')!.textContent).toContain('Edit');

    selectedTenantId.set('t2'); // select a different tenant
    fixture.detectChanges();

    // The form returned to create mode, so a Save can no longer target the previous tenant's plan.
    expect(el.querySelector('h4')!.textContent).toContain('New plan');
  });
});
