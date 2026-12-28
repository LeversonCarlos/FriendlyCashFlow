import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../core/api/api-error';
import { CURRENCIES, Member, WorkspaceRole } from '../../core/api/models';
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

/** The workspace in use and the people who share it, each with what they are allowed to do. */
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
    .panel {
      margin-bottom: 16px;
    }
    .about {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 12px;
      padding: 20px 22px;
    }
    .currency {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 6px 16px;
      padding: 16px 22px;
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
      padding: 16px 18px;
      border-top: 1px solid var(--fcf-line);
    }
    .roles {
      display: grid;
      gap: 4px;
      margin: 0;
      padding: 0 22px 18px;
      list-style: none;
    }
    @media (max-width: 719px) {
      .invite {
        grid-template-columns: minmax(0, 1fr);
      }
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <section class="panel">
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
          <p class="hint">
            {{ t('workspace.currencyHint', { sample: fmt.money(1234.56) }) }}
          </p>
        </div>
      </section>

      <section class="panel">
        <div class="panel-head">
          <h2>{{ t('workspace.membersTitle') }}</h2>
          <span class="hint">{{ t('workspace.membersHint') }}</span>
        </div>
        <fcf-load-state [of]="members" (retry)="load()" />
        <ul class="list">
          @for (member of members.value(); track member.userId) {
            <li>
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

        @if (session.isOwner()) {
          <form class="field-row invite" (ngSubmit)="add()">
            <mat-form-field>
              <mat-label>{{ t('workspace.memberEmail') }}</mat-label>
              <input matInput type="email" name="email" [(ngModel)]="email" />
              <mat-hint [class.critical]="!!failure()">{{
                failure() ?? t('workspace.memberEmailHint')
              }}</mat-hint>
            </mat-form-field>
            <mat-form-field>
              <mat-label>{{ t('workspace.role') }}</mat-label>
              <mat-select name="role" [(ngModel)]="role">
                @for (option of roles; track option) {
                  <mat-option [value]="option">{{ t('roles.' + option) }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            <button matButton="filled" type="submit" [disabled]="!email().trim()">
              {{ t('workspace.addMember') }}
            </button>
          </form>
        }

        <ul class="roles muted small">
          @for (role of roles; track role) {
            <li>
              <strong>{{ t('roles.' + role) }}</strong>: {{ t('workspace.roleMeaning.' + role) }}
            </li>
          }
        </ul>
      </section>
    </ng-container>
  `,
})
export class WorkspaceSection {
  private readonly api = inject(WorkspaceApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly roles = ROLES;
  /** The ones on offer, and the one in use when it was set through the API to something else. */
  protected readonly currencies = computed(() => {
    const current = this.session.workspace()?.currency;
    return current && !CURRENCIES.some((code) => code === current)
      ? [...CURRENCIES, current]
      : [...CURRENCIES];
  });

  protected readonly members = new Loadable<Member[]>();
  protected readonly email = signal('');
  protected readonly role = signal<WorkspaceRole>('editor');
  protected readonly failure = signal<string | null>(null);

  constructor() {
    this.load();
  }

  protected load(): void {
    void this.members.load(() => this.api.members());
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

  protected async add(): Promise<void> {
    this.failure.set(null);
    try {
      await this.api.addMember(this.email().trim(), this.role());
      this.email.set('');
      this.load();
      this.notifier.done('workspace.memberAdded');
    } catch (error) {
      this.failure.set(error instanceof ApiError && error.message ? error.message : null);
      if (!this.failure()) this.notifier.failed(error);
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
