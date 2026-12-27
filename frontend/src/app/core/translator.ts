import { Injectable, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoService } from '@jsverse/transloco';

/**
 * Translations for code that runs inside `computed`, such as chart labels: reading a text here
 * makes the computation run again when the language changes and its dictionary has arrived.
 * Templates use the `*transloco` directive instead.
 */
@Injectable({ providedIn: 'root' })
export class Translator {
  private readonly i18n = inject(TranslocoService);
  private readonly dictionary = toSignal(this.i18n.selectTranslation());

  text(key: string, params?: Record<string, unknown>): string {
    this.dictionary();
    return this.i18n.translate(key, params);
  }
}
