import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { Invitation } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { LoadState } from '../../shared/load-state';
import { WayIn } from './way-in';

const GONE = 410;

@Component({
  selector: 'fcf-invite',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, TranslocoDirective, LoadState, WayIn],
  styleUrl: './sign-in.scss',
  template: `
    <fcf-way-in *transloco="let t">
      @if (gone(); as error) {
        <div class="heading">
          <h1>{{ t('invite.goneTitle') }}</h1>
          <p class="muted">{{ error.message }}</p>
        </div>
        <a matButton="filled" class="submit" routerLink="/">
          {{ t(session.signedIn() ? 'invite.home' : 'auth.signIn') }}
        </a>
      } @else if (!shown()) {
        <fcf-load-state [of]="invitation" (retry)="load()" />
      }

      @if (shown(); as invitation) {
        @if (mine()) {
          <div class="heading">
            <h1>{{ invitation.workspace }}</h1>
            <p class="muted">
              {{
                t('invite.from', {
                  name: invitation.invitedBy,
                  role: t('roles.' + invitation.role),
                })
              }}
            </p>
          </div>
          <button
            matButton="filled"
            class="submit"
            type="button"
            [disabled]="busy()"
            (click)="accept()"
          >
            {{ t('invite.accept') }}
          </button>
        } @else {
          <div class="heading">
            <h1>{{ t('invite.otherTitle') }}</h1>
            <p class="muted">{{ t('invite.other', { email: invitation.email }) }}</p>
            <p class="muted">{{ t('invite.account', { email: session.user()?.email }) }}</p>
          </div>
          <button
            matButton="filled"
            class="submit"
            type="button"
            [disabled]="busy()"
            (click)="changeAccount()"
          >
            {{ t('invite.changeAccount') }}
          </button>
          <p class="switch">
            <a routerLink="/">{{ t('invite.home') }}</a>
          </p>
        }
      }
    </fcf-way-in>
  `,
})
export class Invite {
  private readonly api = inject(WorkspaceApi);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);
  private readonly fragment = toSignal(inject(ActivatedRoute).fragment);
  protected readonly session = inject(Session);

  protected readonly invitation = new Loadable<Invitation>();
  protected readonly busy = signal(false);

  protected readonly gone = computed(() => {
    const error = this.invitation.error();
    return error instanceof ApiError && error.status === GONE ? error : null;
  });
  protected readonly shown = computed(() =>
    this.session.signedIn() && !this.invitation.error() ? this.invitation.value() : null,
  );
  protected readonly mine = computed(
    () => this.session.user()?.email.toLowerCase() === this.shown()?.email,
  );

  private readonly token = computed(() => this.fragment() ?? '');

  constructor() {
    effect(() => {
      this.token();
      untracked(() => void this.load());
    });
  }

  protected async load(): Promise<void> {
    const token = this.token();
    const signedIn = this.session.signedIn() || (await this.session.renew());
    await this.invitation.load(() => this.api.invitation(token));
    const invitation = this.invitation.value();
    if (signedIn || this.invitation.error() || !invitation) return;
    await this.router.navigate([invitation.hasAccount ? '/sign-in' : '/sign-up'], {
      fragment: token,
      replaceUrl: true,
    });
  }

  protected async accept(): Promise<void> {
    this.busy.set(true);
    try {
      this.session.open(await this.api.accept(this.token()));
      await this.router.navigate(['/'], { replaceUrl: true });
    } catch (error) {
      this.notifier.failed(error);
      void this.load();
    } finally {
      this.busy.set(false);
    }
  }

  protected async changeAccount(): Promise<void> {
    this.busy.set(true);
    try {
      await this.session.signOut();
      await this.load();
    } finally {
      this.busy.set(false);
    }
  }
}
