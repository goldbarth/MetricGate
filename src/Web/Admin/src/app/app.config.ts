import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';

import { routes } from './app.routes';
import { csrfInterceptor } from './csrf.interceptor';
import { authErrorInterceptor } from './auth-error.interceptor';
import { Auth } from './auth/auth';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Zoneless change detection (signal-first, #171). Angular 21 omits zone.js for new apps
    // and runs zoneless by default; the provider is set explicitly so the configuration is
    // unambiguous and intentional rather than implied by the absence of zone.js.
    provideZonelessChangeDetection(),
    provideRouter(routes),
    // withFetch enables the fetch-based HttpClient that httpResource builds on; the CSRF
    // interceptor attaches the BFF's X-CSRF header (ADR-010), and the auth-error interceptor
    // turns a mid-session 401 into a re-login rather than a stuck error (#187).
    provideHttpClient(withFetch(), withInterceptors([csrfInterceptor, authErrorInterceptor])),
    // Resolve the BFF session once before the app renders (#172) so the shell and components
    // have the user context immediately and the auth guard reads a settled signal. The load
    // never rejects (no session → unauthenticated), so it cannot block bootstrap.
    provideAppInitializer(() => inject(Auth).ensureLoaded()),
  ],
};
