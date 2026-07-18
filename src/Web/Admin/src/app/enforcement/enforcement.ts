import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom, merge, Observable, Subject } from 'rxjs';
import { map, scan, shareReplay } from 'rxjs/operators';

import { CheckOutcome, CheckResponse, CheckSample, toCheckErrorMessage } from './check-result';

/** Most recent samples kept on the timeline; older ones fall off so the chart and log stay bounded. */
const MaxHistory = 50;

/** A fold applied to the history: append this check, or clear the timeline. */
type HistoryOp = (history: CheckSample[]) => CheckSample[];

/**
 * The demo check edge (#184) and the live request history (#185). Firing a check hits the BFF
 * (`POST /api/check`), which attaches the server-held demo key and relays the decision; the key never
 * reaches the browser (src/Bff/CLAUDE.md).
 *
 * Two shapes of state, split by their nature per the scope's reactivity decision (ADR-010/011): a
 * single check is a fire-and-await action returning its outcome, while the history is genuinely
 * time-dimensioned — each check is an event folded into a running series, so it is modelled as an
 * RxJS stream rather than a signal. The X-CSRF header the mutating call needs is added by the global
 * interceptor.
 */
@Injectable({ providedIn: 'root' })
export class Enforcement {
  private readonly http = inject(HttpClient);

  private readonly samples = new Subject<CheckSample>();
  private readonly clears = new Subject<void>();

  /**
   * The live history of checks over time, oldest first, capped at {@link MaxHistory}. Built by folding
   * two event streams — a recorded check appends, a clear resets — with `scan`, which is the case the
   * scope reserves RxJS for: a stream accumulated over time. `shareReplay` keeps one buffered history
   * so a late subscriber (the history view) receives the current series, not an empty one.
   */
  readonly history$: Observable<CheckSample[]> = merge(
    this.samples.pipe(
      map(
        (sample): HistoryOp =>
          (history) =>
            [...history, sample].slice(-MaxHistory),
      ),
    ),
    this.clears.pipe(map((): HistoryOp => () => [])),
  ).pipe(
    scan((history, op) => op(history), [] as CheckSample[]),
    shareReplay({ bufferSize: 1, refCount: false }),
  );

  constructor() {
    // Activate the accumulation eagerly (the service is an app-lifetime singleton) so checks recorded
    // before the history view subscribes are still folded in, and the shareReplay always holds the
    // latest series for a late subscriber.
    this.history$.subscribe();
  }

  /**
   * Runs one demo check and records it on the history. Returns the enforcement decision (allow or deny
   * — a deny is a decision, not a thrown error, since Enforcement answers 200 for both) or a mapped
   * transport/availability error. Both outcomes are recorded so the timeline shows denials and
   * backend-down moments alongside the allows.
   */
  async check(): Promise<CheckOutcome> {
    const outcome = await this.runCheck();
    this.samples.next({ at: Date.now(), outcome });
    return outcome;
  }

  /** Clears the live history back to empty. */
  clearHistory(): void {
    this.clears.next();
  }

  private async runCheck(): Promise<CheckOutcome> {
    try {
      const response = await firstValueFrom(this.http.post<CheckResponse>('/api/check', null));
      return { kind: 'decision', response };
    } catch (error) {
      const response = error as HttpErrorResponse;
      return { kind: 'error', message: toCheckErrorMessage(response.status) };
    }
  }
}
