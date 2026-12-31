import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';

export type Language = 'pt-BR' | 'en-US';
export type Theme = 'system' | 'light' | 'dark';

export const LANGUAGES: readonly Language[] = ['pt-BR', 'en-US'];

const STORAGE_KEY = 'fcf.preferences';

interface Stored {
  theme: Theme;
  compactMenu: boolean | null;
  countInactive: boolean;
}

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
  readonly compactMenu = signal<boolean>(
    this.stored.compactMenu ?? (this.document.defaultView?.innerWidth ?? 1440) < 1200,
  );
  private menuChosen = this.stored.compactMenu !== null;
  readonly countInactive = signal<boolean>(this.stored.countInactive);

  constructor() {
    effect(() => {
      const root = this.document.documentElement;
      root.lang = this.language();
      root.dataset['theme'] = this.theme();
      this.write({
        theme: this.theme(),
        compactMenu: this.menuChosen ? this.compactMenu() : null,
        countInactive: this.countInactive(),
      });
    });
  }

  toggleMenu(): void {
    this.menuChosen = true;
    this.compactMenu.update((compact) => !compact);
  }

  private read(): Stored {
    const fallback: Stored = { theme: 'system', compactMenu: null, countInactive: false };
    try {
      const { theme, compactMenu, countInactive } = JSON.parse(
        localStorage.getItem(STORAGE_KEY) ?? '{}',
      );
      return {
        theme: theme ?? fallback.theme,
        compactMenu: typeof compactMenu === 'boolean' ? compactMenu : null,
        countInactive: countInactive === true,
      };
    } catch {
      return fallback;
    }
  }

  private write(value: Stored): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(value));
    } catch {
      // Private browsing may refuse storage.
    }
  }
}
