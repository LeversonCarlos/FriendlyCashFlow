import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { Session } from '../../core/auth/session';
import { Icon, IconName } from '../../shared/icon';
import { AssistantSection } from './assistant-section';
import { AuditSection } from './audit-section';
import { PreferencesSection } from './preferences-section';
import { ProfileSection } from './profile-section';
import { TokensSection } from './tokens-section';
import { WorkspaceSection } from './workspace-section';

type Section = 'preferences' | 'profile' | 'workspace' | 'tokens' | 'assistant' | 'audit';

const SECTIONS: { id: Section; icon: IconName; ownerOnly?: boolean }[] = [
  { id: 'preferences', icon: 'language' },
  { id: 'profile', icon: 'user' },
  { id: 'workspace', icon: 'users' },
  { id: 'tokens', icon: 'key' },
  { id: 'assistant', icon: 'sparkles' },
  { id: 'audit', icon: 'audit', ownerOnly: true },
];

@Component({
  selector: 'fcf-settings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TranslocoDirective,
    Icon,
    AssistantSection,
    AuditSection,
    PreferencesSection,
    ProfileSection,
    TokensSection,
    WorkspaceSection,
  ],
  styles: `
    .tabs {
      display: flex;
      overflow-x: auto;
    }
    .tabs button {
      flex: 1;
      justify-content: center;
    }
    // The audit trail is a list with its own bars: it takes the whole body and scrolls inside.
    .screen-body.whole {
      display: flex;
      flex-direction: column;
      overflow: hidden;
    }
    .screen-body.whole > * {
      flex: 1;
      min-height: 0;
    }
  `,
  template: `
    <div class="screen" *transloco="let t">
      <header class="screen-head">
        <h1>{{ t('settings.title') }}</h1>
        <div class="segmented tabs" role="tablist">
          @for (option of sections(); track option.id) {
            <button
              type="button"
              role="tab"
              [attr.aria-selected]="section() === option.id"
              (click)="show(option.id)"
            >
              <fcf-icon [name]="option.icon" [size]="16" /> {{ t('settings.tabs.' + option.id) }}
            </button>
          }
        </div>
      </header>

      <div
        class="screen-body"
        [class.padded]="section() !== 'audit'"
        [class.whole]="section() === 'audit'"
      >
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
          @case ('assistant') {
            <fcf-assistant-section />
          }
          @case ('audit') {
            <fcf-audit-section />
          }
        }
      </div>
    </div>
  `,
})
export class SettingsPage {
  private readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly query = toSignal(this.route.queryParamMap, {
    initialValue: this.route.snapshot.queryParamMap,
  });

  protected readonly sections = computed(() =>
    SECTIONS.filter((section) => !section.ownerOnly || this.session.isOwner()),
  );
  /** The tab lives in the address (`?section=audit`), so a link can open any of them. */
  protected readonly section = computed<Section>(() => {
    const asked = this.query().get('section');
    return this.sections().find((section) => section.id === asked)?.id ?? 'preferences';
  });

  /** What belonged to the tab being left, such as the round a link pointed at, goes away. */
  protected show(section: Section): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { section } });
  }
}
