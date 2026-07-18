import { Component, computed, inject } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';

import { Enforcement } from '../enforcement';
import { CheckSample, denyReasonLabel } from '../check-result';

/** A point in the timeline's normalised viewBox space. */
interface Point {
  x: number;
  y: number;
}

/** One row of the history log, newest first — a compact reading of each recorded check. */
interface TimelineRow {
  at: number;
  kind: 'allow' | 'deny' | 'error';
  detail: string;
  tokens: number | null;
  quota: number | null;
}

/** The timeline geometry the template draws: two series plus the deny markers, in viewBox space. */
interface Chart {
  hasPoints: boolean;
  tokenLine: string;
  quotaLine: string;
  denyMarks: Point[];
}

/**
 * Live request history (#185). Subscribes to the enforcement history stream and draws it over time: a
 * gold token-bucket line and a steel fixed-window quota line, both plotted against the wall-clock
 * instant of each check. Because the x-axis is time, waiting between checks shows the bucket refilling
 * (the token line rises in the gap), while hammering shows it draining toward a rate-limited deny —
 * the two counter strategies (ADR-004) made legible across requests.
 *
 * The stream is RxJS (the scope's reserved case for time-dimensioned state); the component reads it as
 * a signal via `toSignal` so the zoneless template re-renders as the history grows.
 */
@Component({
  selector: 'app-check-history',
  imports: [DecimalPipe],
  templateUrl: './check-history.html',
  styleUrl: './check-history.css',
})
export class CheckHistory {
  private readonly enforcement = inject(Enforcement);

  // Normalised drawing space; the SVG scales it to its rendered width via viewBox.
  private readonly width = 100;
  private readonly height = 40;
  private readonly pad = 3;

  protected readonly history = toSignal(this.enforcement.history$, {
    initialValue: [] as CheckSample[],
  });

  protected readonly isEmpty = computed(() => this.history().length === 0);

  /** The log rows, newest first — the reverse of the oldest-first series the chart plots. */
  protected readonly rows = computed<TimelineRow[]>(() => this.history().map(toRow).reverse());

  protected readonly chart = computed<Chart>(() => this.buildChart(this.history()));

  protected clear(): void {
    this.enforcement.clearHistory();
  }

  protected time(at: number): string {
    return new Date(at).toLocaleTimeString();
  }

  private buildChart(samples: CheckSample[]): Chart {
    const empty: Chart = { hasPoints: false, tokenLine: '', quotaLine: '', denyMarks: [] };
    if (samples.length === 0) {
      return empty;
    }

    const times = samples.map((s) => s.at);
    const t0 = Math.min(...times);
    const span = Math.max(Math.max(...times) - t0, 1);
    const innerW = this.width - this.pad * 2;
    const innerH = this.height - this.pad * 2;

    const xOf = (at: number): number => this.pad + ((at - t0) / span) * innerW;
    const yOf = (value: number, ceiling: number): number => {
      const fraction = ceiling > 0 ? Math.max(0, Math.min(1, value / ceiling)) : 0;
      return this.pad + (1 - fraction) * innerH;
    };

    // One pass over the samples: allow samples carry counter state and drive both series; deny samples
    // become baseline markers (a denied request draws no budget, so it has no counter point to plot);
    // errors leave no mark on the chart and live only in the log.
    const tokenDots: Point[] = [];
    const quotaDots: Point[] = [];
    const denyMarks: Point[] = [];
    for (const sample of samples) {
      if (sample.outcome.kind !== 'decision') {
        continue;
      }
      const response = sample.outcome.response;
      if (response.decision === 'allow' && response.counters && response.plan) {
        tokenDots.push({
          x: xOf(sample.at),
          y: yOf(response.counters.rateLimitTokensRemaining, response.plan.rateLimitCapacity),
        });
        quotaDots.push({
          x: xOf(sample.at),
          y: yOf(response.counters.quotaRemaining, response.plan.monthlyQuota),
        });
      } else if (response.decision === 'deny') {
        denyMarks.push({ x: xOf(sample.at), y: this.height - this.pad });
      }
    }

    if (tokenDots.length === 0 && denyMarks.length === 0) {
      return empty;
    }

    return {
      hasPoints: true,
      tokenLine: polyline(tokenDots),
      quotaLine: polyline(quotaDots),
      denyMarks,
    };
  }
}

function polyline(points: Point[]): string {
  return points.map((p) => `${p.x},${p.y}`).join(' ');
}

function toRow(sample: CheckSample): TimelineRow {
  if (sample.outcome.kind === 'error') {
    return {
      at: sample.at,
      kind: 'error',
      detail: sample.outcome.message,
      tokens: null,
      quota: null,
    };
  }

  const response = sample.outcome.response;
  if (response.decision === 'deny') {
    return {
      at: sample.at,
      kind: 'deny',
      detail: denyReasonLabel(response.reason),
      tokens: null,
      quota: null,
    };
  }

  return {
    at: sample.at,
    kind: 'allow',
    detail: 'Admitted',
    tokens: response.counters?.rateLimitTokensRemaining ?? null,
    quota: response.counters?.quotaRemaining ?? null,
  };
}
