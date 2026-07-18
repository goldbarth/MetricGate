import { Component, computed, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';

import { Enforcement } from '../enforcement';
import { CheckOutcome, CheckResponse, denyReasonLabel } from '../check-result';

/**
 * Enforcement demo widget (#184). Fires a single check at the BFF's demo edge and shows the latest
 * decision: allow or deny with its reason, and — on an allow — the remaining counter state (#183). It
 * consumes real budget, so hammering the button walks the rate-limit bucket down and eventually trips
 * a `rate_limited` deny, making both outcomes reachable from the same key.
 *
 * Latest-only by design: the time-dimensioned request history and refill visualization are #185. Here
 * a single latched outcome keeps the widget a clean read of "what happened on the last request".
 */
@Component({
  selector: 'app-check-demo',
  imports: [DecimalPipe],
  templateUrl: './check-demo.html',
  styleUrl: './check-demo.css',
})
export class CheckDemo {
  private readonly enforcement = inject(Enforcement);

  protected readonly pending = signal(false);
  protected readonly outcome = signal<CheckOutcome | null>(null);

  /** The decision when the last outcome carried one; null before the first check or on a transport error. */
  protected readonly decision = computed<CheckResponse | null>(() => {
    const outcome = this.outcome();
    return outcome?.kind === 'decision' ? outcome.response : null;
  });

  /** The transport/availability error message when the last check failed to produce a decision. */
  protected readonly errorMessage = computed<string | null>(() => {
    const outcome = this.outcome();
    return outcome?.kind === 'error' ? outcome.message : null;
  });

  /** The human deny wording when the last decision was a deny, else null (an allow has no reason). */
  protected readonly denyLabel = computed<string | null>(() => {
    const decision = this.decision();
    return decision?.decision === 'deny' ? denyReasonLabel(decision.reason) : null;
  });

  protected async send(): Promise<void> {
    if (this.pending()) {
      return;
    }
    this.pending.set(true);
    const outcome = await this.enforcement.check();
    this.outcome.set(outcome);
    this.pending.set(false);
  }

  /**
   * A remaining value as a percentage of its plan ceiling, for the meter fill. The fill is the live
   * headroom left on the bus, so it shrinks as budget is drawn down; clamps to [0, 100] and reads 0
   * when either side is missing so the track renders empty rather than throwing.
   */
  protected remainingPct(
    remaining: number | undefined,
    ceiling: number | null | undefined,
  ): number {
    if (remaining == null || ceiling == null || ceiling <= 0) {
      return 0;
    }
    return Math.max(0, Math.min(100, (remaining / ceiling) * 100));
  }
}
