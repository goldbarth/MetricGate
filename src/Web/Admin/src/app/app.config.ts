import { ApplicationConfig, provideBrowserGlobalErrorListeners, provideZonelessChangeDetection } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';

import { routes } from './app.routes';
import { csrfInterceptor } from './csrf.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Zoneless change detection (signal-first, #171). Angular 21 omits zone.js for new apps
    // and runs zoneless by default; the provider is set explicitly so the configuration is
    // unambiguous and intentional rather than implied by the absence of zone.js.
    provideZonelessChangeDetection(),
    provideRouter(routes),
    // withFetch enables the fetch-based HttpClient that httpResource builds on; the CSRF
    // interceptor attaches the BFF's X-CSRF header to mutating requests (ADR-010).
    provideHttpClient(withFetch(), withInterceptors([csrfInterceptor])),
  ]
};
