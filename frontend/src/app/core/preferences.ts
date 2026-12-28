import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';

export type Language = 'pt-BR' | 'en-US';
export type Theme = 'system' | 'light' | 'dark';

export const LANGUAGES: readonly Language[] = ['pt-BR', 'en-US'];
export const CURRENCIES = ['BRL', 'USD', 'EUR', 'GBP'] as const;
export type Currency = (typeof CURRENCIES)[number];

const STORAGE_KEY = 'fcf.preferences';

interface Stored {
  theme: Theme;
  currency: Currency;
  /** Null until the person chooses: the menu then follows the width of the window. */
  compactMenu: boolean | null;
}

/**
 * What the person chose for this device: appearance and currency, kept in the browser. The
 * language is not a choice: the application speaks the one the browser asks for.
 */
@Injectable({ providedIn: 'root' })
export class Preferences {
  private readonly document = inject(DOCUMENT);
  private readonly stored = this.read();

  readonly language = signal<Language>(
    this.document.defaultView?.navigator.language.toLowerCase().startsWith('pt')
      ? 'pt-BR'
      : 'en-US',
  ).asReadonly();
  readonly theme = signal<Theme>(this.stored.theme);
  readonly currency = signal<Currency>(this.stored.currency);
  /** The side menu as a strip of icons. Until the person chooses, a narrow window starts with it. */
  readonly compactMenu = signal<boolean>(
    this.stored.compactMenu ?? (this.document.defaultView?.innerWidth ?? 1440) < 1200,
  );
  private menuChosen = this.stored.compactMenu !== null;

  constructor() {
    effect(() => {
      const root = this.document.documentElement;
      root.lang = this.language();
      root.dataset['theme'] = this.theme();
      this.write({
        theme: this.theme(),
        currency: this.currency(),
        compactMenu: this.menuChosen ? this.compactMenu() : null,
      });
    });
  }

  toggleMenu(): void {
    this.menuChosen = true;
    this.compactMenu.update((compact) => !compact);
  }

  private read(): Stored {
    const fallback: Stored = { theme: 'system', currency: 'BRL', compactMenu: null };
    try {
      const { theme, currency, compactMenu } = JSON.parse(
        localStorage.getItem(STORAGE_KEY) ?? '{}',
      );
      return {
        theme: theme ?? fallback.theme,
        currency: currency ?? fallback.currency,
        compactMenu: typeof compactMenu === 'boolean' ? compactMenu : null,
      };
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
