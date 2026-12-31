import { Injectable, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoService } from '@jsverse/transloco';

@Injectable({ providedIn: 'root' })
export class Translator {
  private readonly i18n = inject(TranslocoService);
  private readonly dictionary = toSignal(this.i18n.selectTranslation());

  text(key: string, params?: Record<string, unknown>): string {
    this.dictionary();
    return this.i18n.translate(key, params);
  }
}
