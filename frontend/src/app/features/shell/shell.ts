import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogState } from '@angular/material/dialog';
import { MatMenuModule } from '@angular/material/menu';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { SwUpdate } from '@angular/service-worker';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { filter } from 'rxjs';
import { SessionResponse } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { APP_VERSION } from '../../core/version';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Preferences } from '../../core/preferences';
import { ScreenActions } from '../../core/screen-actions';
import { Viewport } from '../../core/viewport';
import { Icon, IconName } from '../../shared/icon';
import { Logo } from '../../shared/logo';
import { EntryEditor, EntryKind } from '../entries/entry-editor';
import { WorkspaceNameDialog } from './workspace-name-dialog';

interface Destination {
  path: string;
  label: string;
  icon: IconName;
  /** Shown in the bar at the bottom of a phone; the others go under "More". */
  primary?: boolean;
}

/**
 * In the order of use: the day to day, then what is planned, then looking back, then what is
 * set up once. The settings are not a place of the ledger: they are reached from the account,
 * at the foot.
 */
const GROUPS: Destination[][] = [
  [
    { path: '/', label: 'nav.home', icon: 'home', primary: true },
    { path: '/entries', label: 'nav.entries', icon: 'entries', primary: true },
    { path: '/search', label: 'nav.search', icon: 'search' },
    { path: '/cards', label: 'nav.cards', icon: 'card', primary: true },
  ],
  [
    { path: '/budget', label: 'nav.budget', icon: 'budget' },
    { path: '/recurrences', label: 'nav.recurrences', icon: 'recurrence' },
  ],
  [{ path: '/reports', label: 'nav.reports', icon: 'chart' }],
  [
    { path: '/accounts', label: 'nav.accounts', icon: 'wallet' },
    { path: '/categories', label: 'nav.categories', icon: 'categories' },
  ],
];
const DESTINATIONS = GROUPS.flat();

/** The three things that can be recorded, each with its own form, its icon and its key. */
const KINDS: { type: EntryKind; icon: IconName; key: string }[] = [
  { type: 'expense', icon: 'arrow-down-right', key: 'D' },
  { type: 'income', icon: 'arrow-up-right', key: 'R' },
  { type: 'transfer', icon: 'transfer', key: 'T' },
];

/** One letter each, so that recording does not need the mouse. */
const SHORTCUTS: Record<string, EntryKind> = { d: 'expense', r: 'income', t: 'transfer' };

/** The frame around every signed-in screen: where to go, which workspace is open, and "new entry". */
@Component({
  selector: 'fcf-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatButtonModule,
    MatMenuModule,
    MatTooltipModule,
    TranslocoDirective,
    Icon,
    Logo,
  ],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  host: { '(document:keydown)': 'shortcut($event)' },
})
export class Shell {
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly workspaces = inject(WorkspaceApi);
  private readonly notifier = inject(Notifier);
  private readonly editor = inject(EntryEditor);
  private readonly window = inject(DOCUMENT).defaultView!;
  protected readonly session = inject(Session);
  protected readonly version = APP_VERSION;
  protected readonly preferences = inject(Preferences);
  protected readonly viewport = inject(Viewport);
  protected readonly screenActions = inject(ScreenActions);
  /**
   * The menu as a strip of icons: every word it had becomes the tip of its icon. It is a choice
   * on a wide window and the only way it fits on a tablet.
   */
  protected readonly compact = computed(
    () => this.viewport.strip() || this.preferences.compactMenu(),
  );
  protected readonly catalog = inject(Catalog);

  protected readonly groups = GROUPS;
  protected readonly kinds = KINDS;
  protected readonly primary = DESTINATIONS.filter((destination) => destination.primary);
  /** What the bar of a phone has no room for, keeping the groups it comes from. */
  protected readonly more = GROUPS.map((group) =>
    group.filter((destination) => !destination.primary),
  ).filter((group) => group.length > 0);
  protected readonly offline = signal(!this.window.navigator.onLine);
  protected readonly hasCards = computed(() =>
    this.catalog.activeAccounts().some((account) => account.type === 'creditCard'),
  );

  constructor() {
    void this.catalog.load().catch((error) => this.notifier.failed(error));
    this.watchConnection();
    this.offerUpdates();
  }

  protected record(kind: EntryKind): void {
    if (this.session.canEdit()) void this.editor.create(kind);
  }

  /** D, R and T start an expense, an income or a transfer from anywhere, unless the person is typing. */
  protected shortcut(event: KeyboardEvent): void {
    const target = event.target as HTMLElement;
    const typing = target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName);
    if (typing || event.ctrlKey || event.metaKey || event.altKey) return;
    const kind = SHORTCUTS[event.key.toLowerCase()];
    // A form that is on its way out does not hold the keys: Esc and then D opens the next one.
    const busy = this.dialog.openDialogs.some((open) => open.getState() === MatDialogState.OPEN);
    if (kind && !busy) {
      event.preventDefault();
      this.record(kind);
    }
  }

  protected async switchTo(workspaceId: string): Promise<void> {
    try {
      this.enter(await this.workspaces.switchTo(workspaceId));
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  protected createWorkspace(): void {
    this.dialog
      .open<WorkspaceNameDialog, void, string>(WorkspaceNameDialog, { width: '420px' })
      .afterClosed()
      .subscribe(async (name) => {
        if (!name) return;
        try {
          this.enter(await this.workspaces.create(name));
        } catch (error) {
          this.notifier.failed(error);
        }
      });
  }

  protected async signOut(): Promise<void> {
    await this.session.signOut();
    this.catalog.clear();
    await this.router.navigate(['/sign-in']);
  }

  /** Moves into another workspace: everything on screen belongs to the previous one. */
  private enter(session: SessionResponse): void {
    this.session.open(session);
    void this.catalog.reload();
    void this.router.navigate(['/']);
  }

  private watchConnection(): void {
    const update = () => this.offline.set(!this.window.navigator.onLine);
    this.window.addEventListener('online', update);
    this.window.addEventListener('offline', update);
    inject(DestroyRef).onDestroy(() => {
      this.window.removeEventListener('online', update);
      this.window.removeEventListener('offline', update);
    });
  }

  /** When a new version has been downloaded in the background, offers to switch to it. */
  private offerUpdates(): void {
    const updates = inject(SwUpdate);
    const snackBar = inject(MatSnackBar);
    const i18n = inject(TranslocoService);
    if (!updates.isEnabled) return;

    updates.versionUpdates
      .pipe(
        filter((event) => event.type === 'VERSION_READY'),
        takeUntilDestroyed(),
      )
      .subscribe(() =>
        snackBar
          .open(i18n.translate('shell.updateReady'), i18n.translate('shell.updateNow'))
          .onAction()
          .subscribe(() => this.window.location.reload()),
      );
  }
}
