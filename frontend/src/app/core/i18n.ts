import { HttpClient } from '@angular/common/http';
import {
  EnvironmentProviders,
  Injectable,
  effect,
  inject,
  isDevMode,
  makeEnvironmentProviders,
  provideAppInitializer,
} from '@angular/core';
import {
  Translation,
  TranslocoLoader,
  TranslocoService,
  provideTransloco,
} from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { LANGUAGES, Preferences } from './preferences';

@Injectable({ providedIn: 'root' })
class TranslationFiles implements TranslocoLoader {
  private readonly http = inject(HttpClient);

  getTranslation(language: string) {
    return this.http.get<Translation>(`/i18n/${language}.json`);
  }
}

/**
 * Texts in pt-BR and en-US, switched at run time. The dictionary of the chosen language is
 * loaded before the first screen is drawn, so no key ever flashes on screen.
 */
export function provideI18n(): EnvironmentProviders {
  return makeEnvironmentProviders([
    provideTransloco({
      config: {
        availableLangs: [...LANGUAGES],
        defaultLang: 'pt-BR',
        fallbackLang: 'pt-BR',
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
        missingHandler: { useFallbackTranslation: true, logMissingKey: isDevMode() },
      },
      loader: TranslationFiles,
    }),
    provideAppInitializer(() => {
      const i18n = inject(TranslocoService);
      const preferences = inject(Preferences);
      effect(() => i18n.setActiveLang(preferences.language()));
      return firstValueFrom(i18n.load(preferences.language()));
    }),
  ]);
}
