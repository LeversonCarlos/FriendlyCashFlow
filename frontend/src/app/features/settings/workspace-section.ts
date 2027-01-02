import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { CURRENCIES, Member, WorkspaceInvite, WorkspaceRole } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { WorkspaceNameDialog } from '../shell/workspace-name-dialog';

const ROLES: WorkspaceRole[] = ['viewer', 'editor', 'owner'];

@Component({
  selector: 'fcf-workspace-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoDirective,
    Icon,
    LoadState,
  ],
  styles: `
    .about {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 12px;
      padding: 14px 0;
    }
    .currency {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 6px 16px;
      padding: 14px 0;
      border-top: 1px solid var(--fcf-line);
    }
    .currency mat-form-field {
      width: 120px;
    }
    .currency .hint {
      flex: 1 1 320px;
      margin: 0;
    }
    .role-field {
      width: 150px;
    }
    .invite {
      grid-template-columns: minmax(0, 1fr) 160px auto;
      padding: 8px 0;
    }
    .list .title {
      overflow: visible;
      overflow-wrap: anywhere;
      white-space: normal;
    }
    @media (max-width: 599px) {
      .managed,
      .invited {
        flex-wrap: wrap;
      }
      .invited .grow {
        display: contents;
      }
      .invited .title {
        flex-basis: 100%;
      }
      .invited .sub {
        flex: 1;
      }
      .managed .grow {
        flex-basis: 100%;
      }
      .managed .role-field {
        flex: 1;
      }
    }
    @media (max-width: 719px) {
      .invite {
        grid-template-columns: minmax(0, 1fr);
      }
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <section class="section">
        <div class="about">
          <div class="figure grow">
            <span class="label">{{ t('workspace.current') }}</span>
            <span class="value">{{ session.workspace()?.name }}</span>
            <span class="note">{{
              t('workspace.yourRole', { role: t('roles.' + session.workspace()?.role) })
            }}</span>
          </div>
          @if (session.isOwner()) {
            <button matButton="outlined" type="button" (click)="rename()">
              <fcf-icon name="edit" [size]="18" /> {{ t('workspace.rename') }}
            </button>
          }
        </div>
        <div class="currency">
          @if (session.isOwner()) {
            <mat-form-field>
              <mat-label>{{ t('workspace.currency') }}</mat-label>
              <mat-select
                [ngModel]="session.workspace()?.currency"
                (ngModelChange)="changeCurrency($event)"
              >
                @for (currency of currencies(); track currency) {
                  <mat-option [value]="currency">{{ currency }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
          } @else {
            <div class="figure">
              <span class="label">{{ t('workspace.currency') }}</span>
              <span>{{ session.workspace()?.currency }}</span>
            </div>
          }
        </div>
      </section>

      <section class="section">
        <h2 class="section-head">{{ t('workspace.membersTitle') }}</h2>
        <fcf-load-state [of]="members" (retry)="load()" />
        <ul class="list">
          @for (member of members.value(); track member.userId) {
            <li [class.managed]="session.isOwner() && !member.you">
              <div class="grow">
                <div class="title">
                  {{ member.name }}
                  @if (member.you) {
                    <span class="tag brand">{{ t('workspace.you') }}</span>
                  }
                </div>
                <div class="sub">{{ member.email }}</div>
              </div>
              @if (session.isOwner() && !member.you) {
                <mat-form-field class="role-field">
                  <mat-select
                    [ngModel]="member.role"
                    [attr.aria-label]="t('workspace.roleOf', { name: member.name })"
                    (ngModelChange)="changeRole(member, $event)"
                  >
                    @for (role of roles; track role) {
                      <mat-option [value]="role">{{ t('roles.' + role) }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
                <button
                  matIconButton
                  type="button"
                  [attr.aria-label]="t('workspace.removeNamed', { name: member.name })"
                  (click)="remove(member)"
                >
                  <fcf-icon name="delete" />
                </button>
              } @else {
                <span class="tag">{{ t('roles.' + member.role) }}</span>
              }
            </li>
          }
        </ul>
      </section>

      @if (session.isOwner()) {
        <section class="section">
          <h2 class="section-head">{{ t('workspace.invitesTitle') }}</h2>
          <form class="field-row invite" (ngSubmit)="invite()">
            <mat-form-field>
              <mat-label>{{ t('auth.email') }}</mat-label>
              <input
                matInput
                type="email"
                name="invited"
                maxlength="128"
                autocomplete="off"
                email
                #address="ngModel"
                [(ngModel)]="invited"
              />
              @if (address.invalid) {
                <mat-error>{{ t('auth.emailInvalid') }}</mat-error>
              }
            </mat-form-field>
            <mat-form-field>
              <mat-label>{{ t('workspace.role') }}</mat-label>
              <mat-select name="role" [(ngModel)]="role">
                @for (option of roles; track option) {
                  <mat-option [value]="option">{{ t('roles.' + option) }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <button
              matButton="filled"
              type="submit"
              [disabled]="busy() || !invited().trim() || !!address.invalid"
            >
              {{ t('workspace.createInvite') }}
            </button>
          </form>
          <fcf-load-state [of]="invites" (retry)="loadInvites()" />
          <ul class="list">
            @for (invite of invites.value(); track invite.id) {
              <li class="invited">
                <div class="grow">
                  <div class="title">
                    {{ invite.email }} <span class="tag">{{ t('roles.' + invite.role) }}</span>
                  </div>
                  @if (invite.expired) {
                    <div class="sub">
                      {{ t('workspace.inviteExpired', { date: fmt.timestamp(invite.expiresAt) }) }}
                    </div>
                  } @else {
                    <div class="sub">
                      {{ t('workspace.inviteExpires', { date: fmt.timestamp(invite.expiresAt) }) }}
                    </div>
                  }
                </div>
                @if (invite.token; as token) {
                  <button matButton type="button" (click)="copyLink(token)">
                    <fcf-icon name="copy" [size]="18" /> {{ t('workspace.copyLink') }}
                  </button>
                }
                <button
                  matIconButton
                  type="button"
                  [attr.aria-label]="t('workspace.removeInviteNamed', { email: invite.email })"
                  (click)="removeInvite(invite)"
                >
                  <fcf-icon name="delete" />
                </button>
              </li>
            }
          </ul>
        </section>
      }
    </ng-container>
  `,
})
export class WorkspaceSection {
  private readonly api = inject(WorkspaceApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly document = inject(DOCUMENT);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly roles = ROLES;
  protected readonly currencies = computed(() => {
    const current = this.session.workspace()?.currency;
    return current && !CURRENCIES.some((code) => code === current)
      ? [...CURRENCIES, current]
      : [...CURRENCIES];
  });

  protected readonly members = new Loadable<Member[]>();
  protected readonly invites = new Loadable<WorkspaceInvite[]>();
  protected readonly invited = signal('');
  protected readonly role = signal<WorkspaceRole>('editor');
  protected readonly busy = signal(false);

  constructor() {
    this.load();
    if (this.session.isOwner()) this.loadInvites();
  }

  protected load(): void {
    void this.members.load(() => this.api.members());
  }

  protected loadInvites(): void {
    void this.invites.load(() => this.api.invites());
  }

  protected async rename(): Promise<void> {
    const name = await firstValueFrom(
      this.dialog
        .open<WorkspaceNameDialog, string, string>(WorkspaceNameDialog, {
          data: this.session.workspace()?.name,
          width: '420px',
        })
        .afterClosed(),
    );
    if (!name) return;
    await this.attempt(async () => {
      await this.api.change(name);
      this.session.refreshUser(await this.api.me());
    }, 'workspace.renamed');
  }

  protected async changeCurrency(currency: string): Promise<void> {
    const workspace = this.session.workspace();
    if (!workspace || currency === workspace.currency) return;
    await this.attempt(async () => {
      await this.api.change(workspace.name, currency);
      this.session.refreshUser(await this.api.me());
    }, 'workspace.currencyChanged');
  }

  protected async invite(): Promise<void> {
    this.busy.set(true);
    try {
      await this.api.invite(this.invited().trim(), this.role());
      this.invited.set('');
      this.loadInvites();
      this.notifier.done('workspace.inviteCreated');
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async copyLink(token: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(`${this.document.location.origin}/invite#${token}`);
      this.notifier.done('workspace.linkCopied');
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  protected async removeInvite(invite: WorkspaceInvite): Promise<void> {
    const sure =
      invite.expired ||
      (await this.confirm.ask('workspace.confirmRemoveInvite', { email: invite.email }));
    if (!sure) return;
    try {
      await this.api.removeInvite(invite.id);
      this.notifier.done('workspace.inviteRemoved');
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.loadInvites();
    }
  }

  protected changeRole(member: Member, role: WorkspaceRole): Promise<void> {
    return this.attempt(() => this.api.changeRole(member.userId, role), 'workspace.roleChanged');
  }

  protected async remove(member: Member): Promise<void> {
    if (!(await this.confirm.ask('workspace.confirmRemove', { name: member.name }))) return;
    await this.attempt(() => this.api.removeMember(member.userId), 'workspace.memberRemoved');
  }

  private async attempt(action: () => Promise<unknown>, doneKey: string): Promise<void> {
    try {
      await action();
      this.notifier.done(doneKey);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.load();
    }
  }
}
