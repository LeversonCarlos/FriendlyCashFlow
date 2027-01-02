import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Session } from './session';

export const signedInGuard: CanActivateFn = async (_route, state) => {
  const session = inject(Session);
  const router = inject(Router);
  if (session.signedIn() || (await session.renew())) return true;
  return router.createUrlTree(['/sign-in'], {
    queryParams: state.url === '/' ? {} : { returnTo: state.url },
  });
};

export const signedOutGuard: CanActivateFn = async ({ fragment }) => {
  const session = inject(Session);
  const router = inject(Router);
  if (!session.signedIn() && !(await session.renew())) return true;
  return fragment ? router.createUrlTree(['/invite'], { fragment }) : router.createUrlTree(['/']);
};
