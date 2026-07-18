import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';

import { Auth } from './auth/auth';

/**
 * Turns a lapsed BFF session into a defined recovery instead of a stuck error (#187). A 401 on any
 * BFF call except the initial `/bff/user` probe means the session expired mid-use; re-initiate login
 * so the user is bounced through the BFF's OIDC flow rather than left staring at an error panel. The
 * probe is exempt: {@link Auth} resolves that to "unauthenticated" and the route guard owns the
 * first-load redirect, so intercepting it would double-handle the cold start.
 *
 * The error is still re-thrown so each caller's own catch runs (mapping to a UiError, an error state):
 * nothing is swallowed, so there is no silent failure even while the login navigation is starting.
 */
export const authErrorInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(Auth);
  return next(req).pipe(
    catchError((error: unknown) => {
      if (
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        !req.url.startsWith('/bff/user')
      ) {
        auth.login(window.location.pathname);
      }
      return throwError(() => error);
    }),
  );
};
