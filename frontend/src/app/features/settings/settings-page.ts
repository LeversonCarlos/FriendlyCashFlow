import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { Session } from '../../core/auth/session';
import { TabLine } from '../../shared/tab-line';
import { AssistantSection } from './assistant-section';
import { AuditSection } from './audit-section';
import { ImportSection } from './import-section';
import { PreferencesSection } from './preferences-section';
import { ProfileSection } from './profile-section';
import { TokensSection } from './tokens-section';
import { WorkspaceSection } from './workspace-section';

type Section =
  'preferences' | 'profile' | 'workspace' | 'import' | 'tokens' | 'assistant' | 'audit';

const SECTIONS: Section[] = [
  'preferences',
  'profile',
  'workspace',
  'import',
  'tokens',
  'assistant',
  'audit',
];
/** What only the owner of the workspace sees. */
const OWNER_ONLY: Section[] = ['audit'];

@Component({
  selector: 'fcf-settings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TranslocoDirective,
    TabLine,
    AssistantSection,
    AuditSection,
    ImportSection,
    PreferencesSection,
    ProfileSection,
    TokensSection,
    WorkspaceSection,
  ],
  styles: `
    // The audit trail is a list with its own bars: it takes the whole body and scrolls inside.
    .screen-body.whole {
      display: flex;
      flex-direction: column;
      overflow: hidden;
      scrollbar-gutter: auto;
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
      </header>

      <fcf-tab-line
        [options]="sections()"
        [selected]="section()"
        [label]="t('settings.title')"
        (selectedChange)="show($event)"
      >
        <ng-template let-option>{{ t('settings.tabs.' + option) }}</ng-template>
      </fcf-tab-line>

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
          @case ('import') {
            <fcf-import-section />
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
    SECTIONS.filter((section) => !OWNER_ONLY.includes(section) || this.session.isOwner()),
  );
  /** The tab lives in the address (`?section=audit`), so a link can open any of them. */
  protected readonly section = computed<Section>(() => {
    const asked = this.query().get('section');
    return this.sections().find((section) => section === asked) ?? 'preferences';
  });

  /** What belonged to the tab being left, such as the round a link pointed at, goes away. */
  protected show(section: Section): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { section } });
  }
}
