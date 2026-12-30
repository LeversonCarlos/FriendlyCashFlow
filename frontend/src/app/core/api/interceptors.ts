import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { Session } from '../auth/session';
import { Preferences } from '../preferences';
import { ApiError } from './api-error';

const isApi = (url: string) => url.startsWith('/api/');

/** Identifies the user and the language on every call to the API. */
export const credentialsInterceptor: HttpInterceptorFn = (request, next) => {
  if (!isApi(request.url)) return next(request);
  const token = inject(Session).accessToken;
  return next(
    request.clone({
      setHeaders: {
        'Accept-Language': inject(Preferences).language(),
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
    }),
  );
};

const COUNT_INACTIVE = 'includeInactive';

/**
 * Asks every reading to count the accounts taken out of use, while the person wants to see the
 * figures with them. A call that already says what it wants about them is left as it is.
 */
export const countedAccountsInterceptor: HttpInterceptorFn = (request, next) => {
  const asks =
    isApi(request.url) &&
    request.method === 'GET' &&
    !request.params.has(COUNT_INACTIVE) &&
    inject(Preferences).countInactive();
  return next(asks ? request.clone({ setParams: { [COUNT_INACTIVE]: 'true' } }) : request);
};

/**
 * When the short-lived access token expires, renews the session once and repeats the call.
 * If the session cannot be renewed the user goes back to the sign-in page.
 */
export const sessionRenewalInterceptor: HttpInterceptorFn = (request, next) => {
  const session = inject(Session);
  const router = inject(Router);

  return next(request).pipe(
    catchError((failure: HttpErrorResponse) => {
      if (failure.status !== 401 || !isApi(request.url)) return throwError(() => failure);

      return from(session.renew()).pipe(
        switchMap((renewed) => {
          if (!renewed) {
            void router.navigate(['/sign-in'], { queryParams: { returnTo: router.url } });
            return throwError(() => failure);
          }
          return next(
            request.clone({ setHeaders: { Authorization: `Bearer ${session.accessToken}` } }),
          );
        }),
      );
    }),
  );
};

/** Turns HTTP failures into {@link ApiError}, which carries the message already written for the user. */
export const problemDetailsInterceptor: HttpInterceptorFn = (request, next) =>
  next(request).pipe(
    catchError((failure: unknown) =>
      throwError(() => (failure instanceof HttpErrorResponse ? ApiError.from(failure) : failure)),
    ),
  );
