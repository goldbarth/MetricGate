import { HttpInterceptorFn } from '@angular/common/http';

// Every request the admin client makes goes same-origin to the BFF, and Duende's BFF endpoints
// require the static anti-forgery header `X-CSRF: 1` — including GET management/API endpoints such
// as /bff/user and /api/subtree, not only mutating calls (ADR-010, #167). A cross-origin attacker
// cannot set a custom header without a CORS grant, so its presence proves a same-origin caller.
// The header is therefore attached to all outbound requests rather than mutating methods only.
export const csrfInterceptor: HttpInterceptorFn = (req, next) =>
  next(req.clone({ setHeaders: { 'X-CSRF': '1' } }));
