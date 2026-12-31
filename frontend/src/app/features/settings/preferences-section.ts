import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { TranslocoDirective } from '@jsverse/transloco';
import { Preferences, Theme } from '../../core/preferences';
import { Icon, IconName } from '../../shared/icon';

const THEMES: { id: Theme; icon: IconName }[] = [
  { id: 'system', icon: 'theme-system' },
  { id: 'light', icon: 'theme-light' },
  { id: 'dark', icon: 'theme-dark' },
];

/** How this device shows the application: its appearance, and which accounts the figures count. */
@Component({
  selector: 'fcf-preferences-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatSlideToggleModule, TranslocoDirective, Icon],
  styles: `
    .section {
      display: grid;
      justify-items: start;
      gap: 14px;
      max-width: 660px;
    }
    .section-head {
      justify-self: stretch;
    }
    .what {
      margin-left: 6px;
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <section class="section">
        <h2 class="section-head">{{ t('settings.theme') }}</h2>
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
      </section>
      <section class="section">
        <h2 class="section-head">{{ t('settings.inactiveAccounts') }}</h2>
        <mat-slide-toggle
          class="compact"
          hideIcon
          [checked]="preferences.countInactive()"
          (change)="preferences.countInactive.set($event.checked)"
        >
          <span class="what">{{ t('settings.countInactive') }}</span>
        </mat-slide-toggle>
      </section>
    </ng-container>
  `,
})
export class PreferencesSection {
  protected readonly preferences = inject(Preferences);
  protected readonly themes = THEMES;
}
