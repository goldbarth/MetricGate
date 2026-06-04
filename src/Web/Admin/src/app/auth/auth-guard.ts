import { inject } from '@angular/core';
import { CanActivateFn } from '@angular/router';

import { Auth } from './auth';

/**
 * Gates protected routes on the BFF session (#172). It resolves the session (cached after the
 * first load) and lets authenticated users through. When there is no session it starts the
 * BFF's server-side OIDC login with a full-page navigation — login is not a SPA route, so the
 * Angular router must not handle it — preserving the attempted URL as `returnUrl` so the user
 * lands back where they were after signing in.
 */
export const authGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(Auth);

  if (await auth.ensureLoaded()) {
    return true;
  }

  window.location.assign(`/bff/login?returnUrl=${encodeURIComponent(state.url)}`);
  return false;
};
