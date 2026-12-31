import { DOCUMENT } from '@angular/common';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Preferences } from '../../core/preferences';

export interface ChartColors {
  surface: string;
  ink: string;
  inkSoft: string;
  line: string;
  /** Categorical colours, in the fixed order validated for colour-vision deficiency. */
  series: string[];
  /** Money that comes in and money that goes out: the same colours the lists and the bars use. */
  flowIn: string;
  flowOut: string;
}

const SERIES_COUNT = 8;

/**
 * Hands the design tokens to the charts as plain colours. Charts are drawn outside CSS, so the
 * tokens are resolved here for the appearance in use, and again whenever it changes.
 */
@Injectable({ providedIn: 'root' })
export class ChartTheme {
  private readonly document = inject(DOCUMENT);
  private readonly preferences = inject(Preferences);
  private readonly systemDark = signal(false);

  constructor() {
    const media = this.document.defaultView?.matchMedia?.('(prefers-color-scheme: dark)');
    if (media) {
      this.systemDark.set(media.matches);
      media.addEventListener('change', (event) => this.systemDark.set(event.matches));
    }
  }

  readonly dark = computed(() => {
    const theme = this.preferences.theme();
    return theme === 'dark' || (theme === 'system' && this.systemDark());
  });

  readonly colors = computed<ChartColors>(() => {
    const probe = this.document.createElement('span');
    probe.style.colorScheme = this.dark() ? 'dark' : 'light';
    probe.style.display = 'none';
    this.document.body.appendChild(probe);
    const view = this.document.defaultView!;
    const resolve = (token: string) => {
      probe.style.color = `var(--fcf-${token})`;
      return view.getComputedStyle(probe).color;
    };
    try {
      return {
        surface: resolve('surface'),
        ink: resolve('ink'),
        inkSoft: resolve('ink-soft'),
        line: resolve('line'),
        series: Array.from({ length: SERIES_COUNT }, (_, index) => resolve(`series-${index + 1}`)),
        flowIn: resolve('flow-in'),
        flowOut: resolve('flow-out'),
      };
    } finally {
      probe.remove();
    }
  });
}
