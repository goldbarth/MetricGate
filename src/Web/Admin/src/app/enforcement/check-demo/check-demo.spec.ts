import { TestBed } from '@angular/core/testing';

import { CheckDemo } from './check-demo';
import { Enforcement } from '../enforcement';
import { CheckOutcome, CheckResponse } from '../check-result';

const allow: CheckResponse = {
  decision: 'allow',
  reason: null,
  tenantId: 't1',
  plan: { name: 'Demo Plan', monthlyQuota: 1000, rateLimitCapacity: 10, refillRatePerSecond: 1 },
  counters: { rateLimitTokensRemaining: 8.5, quotaRemaining: 940 },
};

const denyRateLimited: CheckResponse = {
  decision: 'deny',
  reason: 'rate_limited',
  tenantId: null,
  plan: null,
  counters: null,
};

describe('CheckDemo', () => {
  let check: ReturnType<typeof vi.fn>;

  function setup() {
    check = vi.fn();
    const fakeEnforcement = { check };
    TestBed.configureTestingModule({
      imports: [CheckDemo],
      providers: [{ provide: Enforcement, useValue: fakeEnforcement as unknown as Enforcement }],
    });
    return TestBed.createComponent(CheckDemo);
  }

  function clickSend(el: HTMLElement) {
    (el.querySelector('.fire') as HTMLButtonElement).click();
  }

  it('shows an idle state before the first check', () => {
    const fixture = setup();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.state-idle')).not.toBeNull();
    expect(el.querySelector('.readout')).toBeNull();
  });

  it('renders an allow decision with its counter state', async () => {
    const fixture = setup();
    check.mockResolvedValue({ kind: 'decision', response: allow } satisfies CheckOutcome);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    clickSend(el);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelector('.badge')?.textContent).toContain('Allow');
    expect(el.querySelector('[role="status"]')).not.toBeNull();
    // Both counters render: a remaining rate-limit token count and a remaining quota.
    const draws = [...el.querySelectorAll('.draw')].map((n) => n.textContent?.trim());
    expect(draws).toEqual(['8.5', '940']);
    expect(el.querySelector('[role="alert"]')).toBeNull();
  });

  it('renders a deny decision with its reason and no counter ladder', async () => {
    const fixture = setup();
    check.mockResolvedValue({ kind: 'decision', response: denyRateLimited } satisfies CheckOutcome);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    clickSend(el);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelector('.badge')?.textContent).toContain('Deny');
    expect(el.querySelector('.reason')?.textContent).toContain('Rate limit exceeded');
    // A deny carries no counters, so the ladder is absent and the footnote explains why.
    expect(el.querySelector('.ladder')).toBeNull();
    expect(el.querySelector('.foot')).not.toBeNull();
  });

  it('surfaces a transport error as an alert, not a decision', async () => {
    const fixture = setup();
    check.mockResolvedValue({
      kind: 'error',
      message: 'The enforcement service could not be reached.',
    } satisfies CheckOutcome);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    clickSend(el);
    await fixture.whenStable();
    fixture.detectChanges();

    const alert = el.querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('could not be reached');
    expect(el.querySelector('.readout')).toBeNull();
  });
});
