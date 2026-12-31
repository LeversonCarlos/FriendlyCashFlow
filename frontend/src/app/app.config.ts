import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, isDevMode, provideBrowserGlobalErrorListeners } from '@angular/core';
import { MAT_DIALOG_DEFAULT_OPTIONS, MatDialogConfig } from '@angular/material/dialog';
import { MAT_FORM_FIELD_DEFAULT_OPTIONS } from '@angular/material/form-field';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { routes } from './app.routes';
import {
  countedAccountsInterceptor,
  credentialsInterceptor,
  problemDetailsInterceptor,
  sessionRenewalInterceptor,
} from './core/api/interceptors';
import { provideDates } from './core/format/date-adapter';
import { provideI18n } from './core/i18n';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(
      withFetch(),
      withInterceptors([
        credentialsInterceptor,
        countedAccountsInterceptor,
        problemDetailsInterceptor,
        sessionRenewalInterceptor,
      ]),
    ),
    provideI18n(),
    provideDates(),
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
      // Replaces Material's defaults instead of merging: without them a dialog loses its role.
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
