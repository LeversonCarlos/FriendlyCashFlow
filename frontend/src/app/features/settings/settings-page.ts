import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { Session } from '../../core/auth/session';
import { Icon, IconName } from '../../shared/icon';
import { AuditSection } from './audit-section';
import { PreferencesSection } from './preferences-section';
import { ProfileSection } from './profile-section';
import { TokensSection } from './tokens-section';
import { WorkspaceSection } from './workspace-section';

type Section = 'preferences' | 'profile' | 'workspace' | 'tokens' | 'audit';

const SECTIONS: { id: Section; icon: IconName; ownerOnly?: boolean }[] = [
  { id: 'preferences', icon: 'language' },
  { id: 'profile', icon: 'user' },
  { id: 'workspace', icon: 'users' },
  { id: 'tokens', icon: 'key' },
  { id: 'audit', icon: 'audit', ownerOnly: true },
];

@Component({
  selector: 'fcf-settings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TranslocoDirective,
    Icon,
    AuditSection,
    PreferencesSection,
    ProfileSection,
    TokensSection,
    WorkspaceSection,
  ],
  styles: `
    .tabs {
      display: flex;
      margin-bottom: 20px;
      overflow-x: auto;
    }
    .tabs button {
      flex: 1;
      justify-content: center;
    }
  `,
  template: `
    <div class="page" *transloco="let t">
      <header class="page-head">
        <h1>{{ t('settings.title') }}</h1>
      </header>

      <div class="segmented tabs" role="tablist">
        @for (option of sections(); track option.id) {
          <button
            type="button"
            role="tab"
            [attr.aria-selected]="section() === option.id"
            (click)="section.set(option.id)"
          >
            <fcf-icon [name]="option.icon" [size]="16" /> {{ t('settings.tabs.' + option.id) }}
          </button>
        }
      </div>

      @switch (section()) {
        @case ('preferences') {
          <fcf-preferences-section />
        }
        @case ('profile') {
          <fcf-profile-section />
        }
        @case ('workspace') {
          <fcf-workspace-section />
        }
        @case ('tokens') {
          <fcf-tokens-section />
        }
        @case ('audit') {
          <fcf-audit-section />
        }
      }
    </div>
  `,
})
export class SettingsPage {
  private readonly session = inject(Session);

  protected readonly section = signal<Section>('preferences');
  protected readonly sections = computed(() =>
    SECTIONS.filter((section) => !section.ownerOnly || this.session.isOwner()),
  );
}
