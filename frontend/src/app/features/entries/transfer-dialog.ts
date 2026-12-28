import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { TransfersApi } from '../../core/api/ledger.api';
import { IsoDate } from '../../core/api/models';
import { today } from '../../core/format/dates';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { DateField } from '../../shared/forms/date-field';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { AccountPicker } from '../../shared/pickers/ledger-pickers';
import { TransferDraft } from './entry-editor';

/**
 * Money that moves between two accounts of the same workspace: from one, to another, how much
 * and when. Paying the invoice of a credit card is this same movement, and the form says so
 * when the destination is a card.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoDirective,
    AccountPicker,
    DateField,
    Icon,
    MoneyInput,
  ],
  styleUrl: './entry-dialog.scss',
  template: `
    <form *transloco="let t" (ngSubmit)="save()" novalidate>
      <h2 mat-dialog-title>
        <fcf-icon [name]="toCard() ? 'card' : 'transfer'" />
        {{
          t(
            toCard()
              ? 'entries.titles.invoicePayment'
              : transferId
                ? 'entries.titles.edit.transfer'
                : 'entries.titles.new.transfer'
          )
        }}
      </h2>

      <mat-dialog-content>
        <div class="form-grid">
          <fcf-account-picker
            class="wide"
            required
            [label]="t(toCard() ? 'entries.payWith' : 'entries.fromAccount')"
            [except]="toAccountId()"
            [(value)]="fromAccountId"
            [error]="fieldError('fromAccountId')"
          />
          <fcf-account-picker
            class="wide"
            required
            [label]="t(toCard() ? 'entries.cardPaid' : 'entries.toAccount')"
            [except]="fromAccountId()"
            [(value)]="toAccountId"
            [error]="fieldError('toAccountId')"
          />

          <mat-form-field>
            <mat-label>{{ t('entries.value') }}</mat-label>
            <input
              matInput
              fcfMoney
              name="value"
              class="num"
              required
              cdkFocusInitial
              [(ngModel)]="value"
            />
            @if (fieldError('value'); as message) {
              <mat-hint class="critical">{{ message }}</mat-hint>
            }
          </mat-form-field>

          <fcf-date-field
            required
            [label]="t('entries.date')"
            [(value)]="date"
            [error]="fieldError('date')"
          />
        </div>
      </mat-dialog-content>

      <mat-dialog-actions>
        @if (transferId) {
          <button matButton class="danger" type="button" [disabled]="busy()" (click)="remove()">
            <fcf-icon name="delete" /> {{ t('common.delete') }}
          </button>
        }
        <span class="spacer"></span>
        <button matButton type="button" [mat-dialog-close]="false">
          {{ t('common.cancel') }}
        </button>
        <button matButton="filled" type="submit" [disabled]="busy()">
          {{ t('common.save') }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
})
export class TransferDialog {
  private readonly reference = inject(MatDialogRef<TransferDialog, boolean>);
  private readonly draft = inject<TransferDraft>(MAT_DIALOG_DATA);
  private readonly transfers = inject(TransfersApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly i18n = inject(TranslocoService);
  private readonly catalog = inject(Catalog);

  protected readonly transferId = this.draft.transferId ?? null;
  protected readonly fromAccountId = signal<number | null>(this.draft.fromAccountId ?? null);
  protected readonly toAccountId = signal<number | null>(this.draft.toAccountId ?? null);
  protected readonly value = signal<number | null>(this.draft.value ?? null);
  protected readonly date = signal<IsoDate | null>(this.draft.date ?? today());

  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);
  protected readonly toCard = computed(
    () => this.catalog.account(this.toAccountId())?.type === 'creditCard',
  );

  constructor() {
    if (this.transferId) void this.load(this.transferId);
  }

  protected async save(): Promise<void> {
    const fromAccountId = this.fromAccountId();
    const toAccountId = this.toAccountId();
    const value = this.value();
    const date = this.date();
    if (fromAccountId == null || toAccountId == null || !value || value <= 0 || !date) {
      const required = [this.i18n.translate('common.required')];
      this.failure.set(
        new ApiError(400, '', 'validation', {
          ...(fromAccountId == null ? { fromAccountId: required } : {}),
          ...(toAccountId == null ? { toAccountId: required } : {}),
          ...(value && value > 0 ? {} : { value: required }),
          ...(date ? {} : { date: required }),
        }),
      );
      return;
    }

    this.busy.set(true);
    this.failure.set(null);
    try {
      const input = { fromAccountId, toAccountId, value, date };
      if (this.transferId) await this.transfers.update(this.transferId, input);
      else await this.transfers.create(input);
      this.notifier.done(this.transferId ? 'entries.saved' : 'entries.transferCreated');
      this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    if (!this.transferId) return;
    if (!(await this.confirm.ask('entries.confirmDeleteTransfer'))) return;

    this.busy.set(true);
    try {
      await this.transfers.remove(this.transferId);
      this.notifier.done('entries.deleted');
      this.reference.close(true);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }

  private async load(id: string): Promise<void> {
    this.busy.set(true);
    try {
      const transfer = await this.transfers.get(id);
      this.fromAccountId.set(transfer.fromAccountId);
      this.toAccountId.set(transfer.toAccountId);
      this.value.set(transfer.value);
      this.date.set(transfer.date);
    } catch (error) {
      this.notifier.failed(error);
      this.reference.close(false);
    } finally {
      this.busy.set(false);
    }
  }
}
