import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { Formatter } from '../../core/format/formatter';
import { CURRENCIES, LANGUAGES, Preferences, Theme } from '../../core/preferences';
import { Icon, IconName } from '../../shared/icon';

const THEMES: { id: Theme; icon: IconName }[] = [
  { id: 'system', icon: 'theme-system' },
  { id: 'light', icon: 'theme-light' },
  { id: 'dark', icon: 'theme-dark' },
];

/** Language, appearance and currency. They belong to this device, not to the account. */
@Component({
  selector: 'fcf-preferences-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, MatFormFieldModule, MatSelectModule, TranslocoDirective, Icon],
  styles: `
    .panel {
      display: grid;
      gap: 22px;
      max-width: 640px;
      padding: 22px;
    }
    .choice {
      display: grid;
      gap: 8px;
    }
    .sample {
      color: var(--fcf-ink-soft);
    }
    mat-form-field {
      max-width: 280px;
    }
  `,
  template: `
    <section class="panel" *transloco="let t">
      <div class="choice">
        <h2>{{ t('settings.language') }}</h2>
        <div class="segmented" role="group">
          @for (language of languages; track language) {
            <button
              type="button"
              [attr.aria-pressed]="preferences.language() === language"
              (click)="preferences.language.set(language)"
            >
              {{ t('languages.' + language) }}
            </button>
          }
        </div>
      </div>

      <div class="choice">
        <h2>{{ t('settings.theme') }}</h2>
        <div class="segmented" role="group">
          @for (theme of themes; track theme.id) {
            <button
              type="button"
              [attr.aria-pressed]="preferences.theme() === theme.id"
              (click)="preferences.theme.set(theme.id)"
            >
              <fcf-icon [name]="theme.icon" [size]="16" /> {{ t('settings.themes.' + theme.id) }}
            </button>
          }
        </div>
      </div>

      <div class="choice">
        <h2>{{ t('settings.currency') }}</h2>
        <mat-form-field>
          <mat-select [(ngModel)]="preferences.currency" [attr.aria-label]="t('settings.currency')">
            @for (currency of currencies; track currency) {
              <mat-option [value]="currency">{{ currency }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <p class="sample">
          {{
            t('settings.currencySample', {
              value: fmt.money(1234.56),
              date: fmt.date('2026-03-08'),
            })
          }}
        </p>
        <p class="muted small">{{ t('settings.deviceNote') }}</p>
      </div>
    </section>
  `,
})
export class PreferencesSection {
  protected readonly preferences = inject(Preferences);
  protected readonly fmt = inject(Formatter);
  protected readonly languages = LANGUAGES;
  protected readonly themes = THEMES;
  protected readonly currencies = CURRENCIES;
}
