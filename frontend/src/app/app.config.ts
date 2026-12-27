import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, isDevMode, provideBrowserGlobalErrorListeners } from '@angular/core';
import { MAT_DIALOG_DEFAULT_OPTIONS, MatDialogConfig } from '@angular/material/dialog';
import { MAT_FORM_FIELD_DEFAULT_OPTIONS } from '@angular/material/form-field';
import { provideRouter, withComponentInputBinding, withInMemoryScrolling } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { routes } from './app.routes';
import {
  credentialsInterceptor,
  problemDetailsInterceptor,
  sessionRenewalInterceptor,
} from './core/api/interceptors';
import { provideI18n } from './core/i18n';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled' }),
    ),
    // Order matters on the way back: the session is renewed on a raw 401 before failures
    // are translated into ApiError for the screens.
    provideHttpClient(
      withFetch(),
      withInterceptors([
        credentialsInterceptor,
        problemDetailsInterceptor,
        sessionRenewalInterceptor,
      ]),
    ),
    provideI18n(),
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
    {
      provide: MAT_FORM_FIELD_DEFAULT_OPTIONS,
      useValue: { appearance: 'outline', subscriptSizing: 'dynamic' },
    },
    {
      provide: MAT_DIALOG_DEFAULT_OPTIONS,
      // These options replace Material's own instead of adding to them, so they start from its
      // defaults: without that a dialog loses its role and is no longer announced as one.
      useValue: {
        ...new MatDialogConfig(),
        autoFocus: 'first-tabbable',
        restoreFocus: true,
        maxWidth: '96vw',
        hasBackdrop: true,
      },
    },
  ],
};
