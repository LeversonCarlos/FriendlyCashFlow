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
import { Invitation, SessionResponse } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { LoadState } from '../../shared/load-state';
import { WayIn } from './way-in';

const GONE = 410;

type Shown = Invitation & { member: boolean };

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
        <div class="heading">
          <h1>{{ invitation.workspace }}</h1>
          <p class="muted">
            {{
              invitation.member
                ? t('invite.already')
                : t('invite.from', {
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
          (click)="enter(invitation)"
        >
          {{ t(invitation.member ? 'invite.open' : 'invite.accept') }}
        </button>
        <p class="switch">
          {{ t('invite.account', { email: session.user()?.email }) }}
          <button type="button" class="link" (click)="changeAccount()">
            {{ t('invite.otherAccount') }}
          </button>
        </p>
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

  protected readonly invitation = new Loadable<Shown>();
  protected readonly busy = signal(false);

  protected readonly gone = computed(() => {
    const error = this.invitation.error();
    return error instanceof ApiError && error.status === GONE ? error : null;
  });
  protected readonly shown = computed(() =>
    this.session.signedIn() && !this.invitation.error() ? this.invitation.value() : null,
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
    await this.invitation.load(async () => {
      const invitation = await this.api.invitation(token);
      const mine = this.session.user()?.workspaces ?? [];
      return { ...invitation, member: mine.some(({ id }) => id === invitation.workspaceId) };
    });
    if (!signedIn && !this.invitation.error())
      void this.router.navigate(['/sign-up'], { fragment: token, replaceUrl: true });
  }

  protected async enter(invitation: Shown): Promise<void> {
    this.busy.set(true);
    try {
      this.session.open(await this.join(invitation));
      await this.router.navigate(['/'], { replaceUrl: true });
    } catch (error) {
      this.notifier.failed(error);
      void this.load();
    } finally {
      this.busy.set(false);
    }
  }

  protected async changeAccount(): Promise<void> {
    await this.session.signOut();
    await this.router.navigate(['/sign-in'], { fragment: this.token() });
  }

  private join(invitation: Shown): Promise<SessionResponse> {
    return invitation.member
      ? this.api.switchTo(invitation.workspaceId)
      : this.api.accept(this.token());
  }
}
