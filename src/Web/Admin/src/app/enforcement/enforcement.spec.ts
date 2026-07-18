import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { firstValueFrom } from 'rxjs';

import { Enforcement } from './enforcement';
import { CheckResponse } from './check-result';

const allow: CheckResponse = {
  decision: 'allow',
  reason: null,
  tenantId: 't1',
  plan: { name: 'Demo Plan', monthlyQuota: 1000, rateLimitCapacity: 10, refillRatePerSecond: 1 },
  counters: { rateLimitTokensRemaining: 9, quotaRemaining: 999 },
};

const denyRateLimited: CheckResponse = {
  decision: 'deny',
  reason: 'rate_limited',
  tenantId: null,
  plan: null,
  counters: null,
};

describe('Enforcement', () => {
  let service: Enforcement;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(Enforcement);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  /** Fires one check and flushes the BFF response (or an error status), resolving when it is recorded. */
  async function fire(body: CheckResponse | null, error?: { status: number }) {
    const pending = service.check();
    const req = httpMock.expectOne('/api/check');
    if (error) {
      req.flush('', { status: error.status, statusText: 'error' });
    } else {
      req.flush(body);
    }
    return pending;
  }

  it('records an allow decision as the outcome', async () => {
    const outcome = await fire(allow);
    expect(outcome).toEqual({ kind: 'decision', response: allow });
  });

  it('records a deny decision as an outcome, not a thrown error', async () => {
    const outcome = await fire(denyRateLimited);
    expect(outcome).toEqual({ kind: 'decision', response: denyRateLimited });
  });

  it('maps a transport failure to an error outcome', async () => {
    const outcome = await fire(null, { status: 502 });
    expect(outcome.kind).toBe('error');
  });

  it('accumulates checks in the live history over time', async () => {
    await fire(allow);
    await fire(denyRateLimited);
    await fire(null, { status: 502 });

    const history = await firstValueFrom(service.history$);
    expect(history.length).toBe(3);
    expect(history.map((s) => s.outcome.kind)).toEqual(['decision', 'decision', 'error']);
  });

  it('caps the history so it stays bounded', async () => {
    for (let i = 0; i < 55; i++) {
      await fire(allow);
    }

    const history = await firstValueFrom(service.history$);
    expect(history.length).toBe(50);
  });

  it('clears the history back to empty', async () => {
    await fire(allow);
    service.clearHistory();

    const history = await firstValueFrom(service.history$);
    expect(history).toEqual([]);
  });
});
