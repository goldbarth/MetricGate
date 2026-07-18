import { TestBed } from '@angular/core/testing';
import { BehaviorSubject } from 'rxjs';

import { CheckHistory } from './check-history';
import { Enforcement } from '../enforcement';
import { CheckResponse, CheckSample } from '../check-result';

const allowResponse: CheckResponse = {
  decision: 'allow',
  reason: null,
  tenantId: 't1',
  plan: { name: 'Demo Plan', monthlyQuota: 1000, rateLimitCapacity: 10, refillRatePerSecond: 1 },
  counters: { rateLimitTokensRemaining: 6, quotaRemaining: 940 },
};

const denyResponse: CheckResponse = {
  decision: 'deny',
  reason: 'rate_limited',
  tenantId: null,
  plan: null,
  counters: null,
};

function allowSample(at: number): CheckSample {
  return { at, outcome: { kind: 'decision', response: allowResponse } };
}

function denySample(at: number): CheckSample {
  return { at, outcome: { kind: 'decision', response: denyResponse } };
}

describe('CheckHistory', () => {
  let history$: BehaviorSubject<CheckSample[]>;
  let clearHistory: ReturnType<typeof vi.fn>;

  function setup() {
    history$ = new BehaviorSubject<CheckSample[]>([]);
    clearHistory = vi.fn();
    const fakeEnforcement = { history$, clearHistory };
    TestBed.configureTestingModule({
      imports: [CheckHistory],
      providers: [{ provide: Enforcement, useValue: fakeEnforcement as unknown as Enforcement }],
    });
    return TestBed.createComponent(CheckHistory);
  }

  it('shows an empty state with no history', () => {
    const fixture = setup();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.state-idle')).not.toBeNull();
    expect(el.querySelector('.timeline')).toBeNull();
    expect((el.querySelector('.clear') as HTMLButtonElement).disabled).toBe(true);
  });

  it('logs each recorded check newest first and draws the timeline', () => {
    const fixture = setup();
    history$.next([allowSample(1000), allowSample(2000), denySample(3000)]);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    // The timeline is drawn, and the log carries one entry per sample, newest first.
    expect(el.querySelector('.timeline')).not.toBeNull();
    const tags = [...el.querySelectorAll('.entry .tag')].map((n) => n.textContent?.trim());
    expect(tags).toEqual(['Deny', 'Allow', 'Allow']);
    // A deny tick is drawn on the baseline; the token line connects the two allow samples.
    expect(el.querySelector('.deny-tick')).not.toBeNull();
    expect(el.querySelector('.line-token')?.getAttribute('points')).toContain(',');
  });

  it('clears the history through the service', () => {
    const fixture = setup();
    history$.next([allowSample(1000)]);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    (el.querySelector('.clear') as HTMLButtonElement).click();

    expect(clearHistory).toHaveBeenCalledOnce();
  });
});
