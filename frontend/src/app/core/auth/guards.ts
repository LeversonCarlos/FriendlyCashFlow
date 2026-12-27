import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Session } from './session';

/** Lets signed-in people through. After a reload the session is first restored from the refresh cookie. */
export const signedInGuard: CanActivateFn = async (_route, state) => {
  const session = inject(Session);
  const router = inject(Router);
  if (session.signedIn() || (await session.renew())) return true;
  return router.createUrlTree(['/sign-in'], {
    queryParams: state.url === '/' ? {} : { returnTo: state.url },
  });
};

/** Keeps whoever is already signed in away from the sign-in pages. */
export const signedOutGuard: CanActivateFn = async () => {
  const session = inject(Session);
  const router = inject(Router);
  return session.signedIn() || (await session.renew()) ? router.createUrlTree(['/']) : true;
};
