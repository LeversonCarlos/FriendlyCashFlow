import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';

export type Language = 'pt-BR' | 'en-US';
export type Theme = 'system' | 'light' | 'dark';

export const LANGUAGES: readonly Language[] = ['pt-BR', 'en-US'];
export const CURRENCIES = ['BRL', 'USD', 'EUR', 'GBP'] as const;
export type Currency = (typeof CURRENCIES)[number];

const STORAGE_KEY = 'fcf.preferences';

interface Stored {
  language: Language;
  theme: Theme;
  currency: Currency;
}

/** What the person chose for this device: language, appearance and currency. Kept in the browser. */
@Injectable({ providedIn: 'root' })
export class Preferences {
  private readonly document = inject(DOCUMENT);
  private readonly stored = this.read();

  readonly language = signal<Language>(this.stored.language);
  readonly theme = signal<Theme>(this.stored.theme);
  readonly currency = signal<Currency>(this.stored.currency);

  constructor() {
    effect(() => {
      const root = this.document.documentElement;
      root.lang = this.language();
      root.dataset['theme'] = this.theme();
      this.write({ language: this.language(), theme: this.theme(), currency: this.currency() });
    });
  }

  private read(): Stored {
    const fallback: Stored = {
      language: this.document.defaultView?.navigator.language.startsWith('pt') ? 'pt-BR' : 'en-US',
      theme: 'system',
      currency: 'BRL',
    };
    try {
      return { ...fallback, ...JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '{}') };
    } catch {
      return fallback;
    }
  }

  private write(value: Stored): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(value));
    } catch {
      // Private browsing may refuse storage; the choice then lasts for this visit only.
    }
  }
}
