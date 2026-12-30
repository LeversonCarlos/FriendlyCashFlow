import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { TranslocoService } from '@jsverse/transloco';
import { ApiError } from './api/api-error';

/** Short messages at the bottom of the screen: what was done, or why it could not be. */
@Injectable({ providedIn: 'root' })
export class Notifier {
  private readonly snackBar = inject(MatSnackBar);
  private readonly i18n = inject(TranslocoService);

  done(key: string, params?: Record<string, unknown>): void {
    this.snackBar.open(this.i18n.translate(key, params), undefined, { duration: 3500 });
  }

  /** Shows a failure. The API already answers in the language of the person. */
  failed(error: unknown): void {
    const message =
      error instanceof ApiError && !error.offline && error.message
        ? error.message
        : this.i18n.translate(
            error instanceof ApiError && error.offline ? 'errors.offline' : 'errors.unexpected',
          );
    this.snackBar.open(message, this.i18n.translate('common.close'), {
      duration: 8000,
      panelClass: 'fcf-snack-error',
    });
  }
}
