import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

import { CheckOutcome, CheckResponse, toCheckErrorMessage } from './check-result';

/**
 * The demo check edge (#184). Fires one enforcement decision at the BFF (`POST /api/check`), which
 * attaches the server-held demo key and relays the decision. The key never reaches the browser
 * (src/Bff/CLAUDE.md) — the widget only asks the BFF to run a check and receives the outcome.
 *
 * A single fire-and-await action rather than a signal resource: a check mutates counter state and is
 * driven by an explicit button press, not by a reactive parameter. RxJS is reserved for the
 * time-dimensioned request history (#185); this issue shows only the latest decision. The X-CSRF
 * header the mutating call needs is added by the global interceptor.
 */
@Injectable({ providedIn: 'root' })
export class Enforcement {
  private readonly http = inject(HttpClient);

  /**
   * Runs one demo check. Returns the enforcement decision (allow or deny — a deny is a decision, not
   * a thrown error, since Enforcement answers 200 for both) or a mapped transport/availability error.
   */
  async check(): Promise<CheckOutcome> {
    try {
      const response = await firstValueFrom(this.http.post<CheckResponse>('/api/check', null));
      return { kind: 'decision', response };
    } catch (error) {
      const response = error as HttpErrorResponse;
      return { kind: 'error', message: toCheckErrorMessage(response.status) };
    }
  }
}
