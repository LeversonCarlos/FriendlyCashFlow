import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { AccountsApi } from '../../core/api/ledger.api';
import { Account, AccountInput, AccountType } from '../../core/api/models';
import { Notifier } from '../../core/notifier';
import { ACCOUNT_TYPES } from '../../shared/account-types';

/** The account to change, or the kind a new one starts as. */
export interface AccountDialogData {
  account?: Account;
  type?: AccountType;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoDirective,
  ],
  template: `
    <form *transloco="let t" (ngSubmit)="save()">
      <h2 mat-dialog-title>{{ t(account ? 'accounts.editTitle' : 'accounts.new') }}</h2>
      <mat-dialog-content>
        <div class="form-grid">
          <mat-form-field class="wide">
            <mat-label>{{ t('accounts.name') }}</mat-label>
            <input matInput name="text" maxlength="500" required [(ngModel)]="text" />
            @if (failure()?.field('text'); as message) {
              <mat-hint class="critical">{{ message }}</mat-hint>
            }
          </mat-form-field>
          <mat-form-field class="wide">
            <mat-label>{{ t('accounts.type') }}</mat-label>
            <mat-select name="type" [(ngModel)]="type">
              @for (option of types; track option) {
                <mat-option [value]="option">{{ t('accountTypes.' + option) }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          @if (type() === 'creditCard') {
            <mat-form-field>
              <mat-label>{{ t('accounts.closingDay') }}</mat-label>
              <input
                matInput
                type="number"
                name="closingDay"
                min="1"
                max="31"
                [(ngModel)]="closingDay"
              />
              @if (failure()?.field('closingDay'); as message) {
                <mat-hint class="critical">{{ message }}</mat-hint>
              }
            </mat-form-field>
            <mat-form-field>
              <mat-label>{{ t('accounts.dueDay') }}</mat-label>
              <input
                matInput
                type="number"
                name="dueDay"
                min="1"
                max="31"
                required
                [(ngModel)]="dueDay"
              />
              @if (failure()?.field('dueDay'); as message) {
                <mat-hint class="critical">{{ message }}</mat-hint>
              }
            </mat-form-field>
          }
          @if (account) {
            <div class="wide">
              <mat-checkbox name="active" [(ngModel)]="active">{{
                t('accounts.active')
              }}</mat-checkbox>
              <p class="muted small">{{ t('accounts.activeHint') }}</p>
            </div>
          }
        </div>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button matButton type="button" mat-dialog-close>{{ t('common.cancel') }}</button>
        <button matButton="filled" type="submit" [disabled]="busy() || !text().trim()">
          {{ t('common.save') }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
})
export class AccountDialog {
  private readonly reference = inject(MatDialogRef<AccountDialog, boolean>);
  private readonly api = inject(AccountsApi);
  private readonly notifier = inject(Notifier);
  private readonly data = inject<AccountDialogData>(MAT_DIALOG_DATA);
  protected readonly account = this.data.account;
  protected readonly types = ACCOUNT_TYPES;

  protected readonly text = signal(this.account?.text ?? '');
  protected readonly type = signal<AccountType>(this.account?.type ?? this.data.type ?? 'bank');
  protected readonly active = signal(this.account?.active ?? true);
  protected readonly closingDay = signal<number | null>(this.account?.closingDay ?? null);
  protected readonly dueDay = signal<number | null>(this.account?.dueDay ?? null);
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);

  protected async save(): Promise<void> {
    const card = this.type() === 'creditCard';
    const input: AccountInput = {
      text: this.text().trim(),
      type: this.type(),
      active: this.active(),
      closingDay: card ? this.closingDay() : null,
      dueDay: card ? this.dueDay() : null,
    };
    this.busy.set(true);
    this.failure.set(null);
    try {
      if (this.account) await this.api.update(this.account.id, input);
      else await this.api.create(input);
      this.notifier.done('accounts.saved');
      this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }
}
