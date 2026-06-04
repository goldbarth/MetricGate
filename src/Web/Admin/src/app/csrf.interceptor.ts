import { HttpInterceptorFn } from '@angular/common/http';

// Mutating requests carry the BFF's static anti-forgery header (ADR-010, #167). The BFF
// rejects state-changing calls to its API endpoints that lack `X-CSRF: 1`; a cross-origin
// attacker cannot set a custom header without a CORS grant, so its presence proves a
// same-origin caller. Safe methods (GET/HEAD/OPTIONS) are exempt and left untouched.
const MUTATING_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

export const csrfInterceptor: HttpInterceptorFn = (req, next) => {
  if (MUTATING_METHODS.has(req.method.toUpperCase())) {
    req = req.clone({ setHeaders: { 'X-CSRF': '1' } });
  }
  return next(req);
};
