import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatMenuModule } from '@angular/material/menu';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { SwUpdate } from '@angular/service-worker';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { filter } from 'rxjs';
import { SessionResponse } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Icon, IconName } from '../../shared/icon';
import { Logo } from '../../shared/logo';
import { EntryEditor } from '../entries/entry-editor';
import { WorkspaceNameDialog } from './workspace-name-dialog';

interface Destination {
  path: string;
  label: string;
  icon: IconName;
  /** Shown in the bar at the bottom of a phone; the others go under "More". */
  primary?: boolean;
}

const DESTINATIONS: Destination[] = [
  { path: '/', label: 'nav.home', icon: 'home', primary: true },
  { path: '/entries', label: 'nav.entries', icon: 'entries', primary: true },
  { path: '/budget', label: 'nav.budget', icon: 'budget', primary: true },
  { path: '/reports', label: 'nav.reports', icon: 'chart' },
  { path: '/recurrences', label: 'nav.recurrences', icon: 'recurrence' },
  { path: '/accounts', label: 'nav.accounts', icon: 'wallet' },
  { path: '/categories', label: 'nav.categories', icon: 'categories' },
  { path: '/import', label: 'nav.import', icon: 'spreadsheet' },
  { path: '/settings', label: 'nav.settings', icon: 'settings' },
];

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
  protected readonly catalog = inject(Catalog);

  protected readonly destinations = DESTINATIONS;
  protected readonly primary = DESTINATIONS.filter((destination) => destination.primary);
  protected readonly secondary = DESTINATIONS.filter((destination) => !destination.primary);
  protected readonly offline = signal(!this.window.navigator.onLine);

  constructor() {
    void this.catalog.load().catch((error) => this.notifier.failed(error));
    this.watchConnection();
    this.offerUpdates();
  }

  protected newEntry(): void {
    if (this.session.canEdit()) void this.editor.create();
  }

  /** "N" starts a new entry from anywhere, unless the person is typing. */
  protected shortcut(event: KeyboardEvent): void {
    const target = event.target as HTMLElement;
    const typing = target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName);
    if (typing || event.ctrlKey || event.metaKey || event.altKey) return;
    if (event.key.toLowerCase() === 'n' && this.dialog.openDialogs.length === 0) {
      event.preventDefault();
      this.newEntry();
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
