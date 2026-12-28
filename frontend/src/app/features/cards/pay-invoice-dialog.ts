import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { CardsApi, Invoice } from '../../core/api/cards.api';
import { IsoDate } from '../../core/api/models';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Notifier } from '../../core/notifier';
import { Preferences } from '../../core/preferences';
import { DateField } from '../../shared/forms/date-field';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { AccountPicker } from '../../shared/pickers/ledger-pickers';

/** "dezembro de 2026", "December 2026": the month of an invoice inside a sentence. */
export function invoiceMonth(language: string, invoice: { year: number; month: number }): string {
  return new Intl.DateTimeFormat(language, { month: 'long', year: 'numeric' }).format(
    new Date(invoice.year, invoice.month - 1, 1),
  );
}

/**
 * Paying the invoice of a card, said the way people say it: this invoice, with that account.
 * What is recorded is a transfer from the account into the card.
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
  styleUrl: '../entries/entry-dialog.scss',
  template: `
    <form *transloco="let t" (ngSubmit)="save()" novalidate>
      <h2 mat-dialog-title>
        <fcf-icon name="card" />
        {{ t('cards.payTitle', { month: month, card: invoice.accountText }) }}
      </h2>

      <mat-dialog-content>
        <div class="form-grid">
          <fcf-account-picker
            class="wide"
            required
            [label]="t('cards.payWith')"
            [except]="invoice.accountId"
            [(value)]="fromAccountId"
            [error]="fieldError('fromAccountId')"
          />

          <mat-form-field>
            <mat-label>{{ t('entries.value') }}</mat-label>
            <input
              matInput
              fcfMoney
              name="amount"
              class="num"
              required
              cdkFocusInitial
              [(ngModel)]="amount"
            />
            @if (fieldError('amount'); as message) {
              <mat-hint class="critical">{{ message }}</mat-hint>
            } @else if (remaining() > 0) {
              <mat-hint>{{ t('cards.staysOpen', { value: fmt.money(remaining()) }) }}</mat-hint>
            } @else {
              <mat-hint>{{ t('cards.openAmount', { value: fmt.money(invoice.open) }) }}</mat-hint>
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
        <span class="spacer"></span>
        <button matButton type="button" [mat-dialog-close]="false">
          {{ t('common.cancel') }}
        </button>
        <button matButton="filled" type="submit" [disabled]="busy()">
          {{ t('cards.pay') }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
})
export class PayInvoiceDialog {
  private readonly reference = inject(MatDialogRef<PayInvoiceDialog, boolean>);
  private readonly api = inject(CardsApi);
  private readonly notifier = inject(Notifier);
  private readonly i18n = inject(TranslocoService);
  protected readonly invoice = inject<Invoice>(MAT_DIALOG_DATA);
  protected readonly fmt = inject(Formatter);

  protected readonly month = invoiceMonth(inject(Preferences).language(), this.invoice);

  protected readonly fromAccountId = signal<number | null>(null);
  protected readonly amount = signal<number | null>(this.invoice.open);
  protected readonly date = signal<IsoDate | null>(today());

  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);
  /** What stays open when less than the whole invoice is paid. */
  protected readonly remaining = computed(() =>
    roundCents(this.invoice.open - (this.amount() ?? 0)),
  );

  protected async save(): Promise<void> {
    const fromAccountId = this.fromAccountId();
    const amount = this.amount();
    const date = this.date();
    if (fromAccountId == null || !amount || amount <= 0 || !date) {
      const required = [this.i18n.translate('common.required')];
      this.failure.set(
        new ApiError(400, '', 'validation', {
          ...(fromAccountId == null ? { fromAccountId: required } : {}),
          ...(amount && amount > 0 ? {} : { amount: required }),
          ...(date ? {} : { date: required }),
        }),
      );
      return;
    }

    this.busy.set(true);
    this.failure.set(null);
    try {
      const { accountId, year, month } = this.invoice;
      await this.api.pay(accountId, year, month, { fromAccountId, amount, date });
      this.notifier.done('cards.paid');
      this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }
}
