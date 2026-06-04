import { computed, inject, Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

/** A single claim as returned by the BFF's `/bff/user` endpoint. */
export interface UserClaim {
  type: string;
  value: unknown;
}

/**
 * Holds the BFF session state for the admin client (#172). The browser never sees a token —
 * authentication lives in the BFF's httpOnly session cookie (ADR-010). This service reads the
 * session's claims from Duende's `/bff/user` management endpoint and exposes them as signals so
 * the guard ([[auth-guard]]) and components share one reactive source of truth.
 */
@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly http = inject(HttpClient);

  private readonly userSig = signal<UserClaim[] | null>(null);

  /** The authenticated user's claims, or null when there is no session. */
  readonly user = this.userSig.asReadonly();
  readonly isAuthenticated = computed(() => this.userSig() !== null);

  /** A display name for the session, falling back through the usual claim types. */
  readonly name = computed(() => {
    const claims = this.userSig();
    if (!claims) {
      return null;
    }
    const lookup = (type: string) => claims.find((c) => c.type === type)?.value as string | undefined;
    return lookup('name') ?? lookup('preferred_username') ?? lookup('sub') ?? null;
  });

  private sessionLoad?: Promise<boolean>;

  /**
   * Loads the session once and caches the in-flight/settled result, so the app initializer and
   * the route guard share a single `/bff/user` round trip rather than each issuing their own.
   */
  ensureLoaded(): Promise<boolean> {
    return (this.sessionLoad ??= this.loadSession());
  }

  private async loadSession(): Promise<boolean> {
    try {
      // /bff/user is a Duende management endpoint and requires the static anti-forgery header
      // even on this GET; without it Duende returns 401 regardless of session state (#167).
      const claims = await firstValueFrom(
        this.http.get<UserClaim[]>('/bff/user', { headers: { 'X-CSRF': '1' } }),
      );
      this.userSig.set(claims);
      return true;
    } catch {
      // 401 (no session) or any failure → treat as unauthenticated; the guard redirects to login.
      this.userSig.set(null);
      return false;
    }
  }
}
