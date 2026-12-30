import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { EntriesApi } from '../../core/api/ledger.api';
import {
  EntryInput,
  IsoDate,
  PatternSuggestion,
  RecurrenceType,
  SeriesScope,
} from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { DateField } from '../../shared/forms/date-field';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { AccountPicker, CategoryPicker } from '../../shared/pickers/ledger-pickers';
import { EntryDraft } from './entry-editor';
import { LastAccount } from './last-account';
import { suggestedDate, suggestedPayDate } from './suggested-date';

const FREQUENCIES: RecurrenceType[] = [
  'weekly',
  'monthly',
  'bimonthly',
  'quarterly',
  'semiYearly',
  'yearly',
];
const SUGGESTION_DELAY = 180;

/**
 * The form of an expense or of an income: which of the two is decided before it opens and does
 * not change inside. Typing the description suggests what was used before and fills in
 * category, account and value, so a usual bill takes a few keystrokes.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoDirective,
    AccountPicker,
    CategoryPicker,
    DateField,
    Icon,
    MoneyInput,
  ],
  templateUrl: './entry-dialog.html',
  styleUrl: './entry-dialog.scss',
  host: { '[class.income]': 'income' },
})
export class EntryDialog {
  private readonly reference = inject(MatDialogRef<EntryDialog, boolean>);
  private readonly draft = inject<EntryDraft>(MAT_DIALOG_DATA);
  private readonly entries = inject(EntriesApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly i18n = inject(TranslocoService);
  private readonly catalog = inject(Catalog);
  private readonly lastAccount = inject(LastAccount);
  protected readonly fmt = inject(Formatter);

  protected readonly type = this.draft.type;
  protected readonly income = this.type === 'income';
  protected readonly editing = this.draft.entry ?? null;
  protected readonly inSeries = !!this.editing?.recurrenceId;
  protected readonly frequencies = FREQUENCIES;

  protected readonly text = signal(this.editing?.text ?? '');
  protected readonly value = signal<number | null>(this.editing?.value ?? null);
  /** What the form opened with when nobody said which account: a guess, replaced by a better one. */
  private readonly guessedAccountId =
    this.editing || this.draft.accountId ? null : this.lastAccount.suggest();
  protected readonly accountId = signal<number | null>(
    this.editing?.accountId ?? this.draft.accountId ?? this.guessedAccountId,
  );
  /** While nobody picked a day, the form keeps suggesting one as the account changes. */
  private dateIsSuggested = !this.editing && !this.draft.date;
  protected readonly dueDate = signal<IsoDate | null>(
    this.editing?.dueDate ?? this.draft.date ?? this.suggestedDate(),
  );
  protected readonly categoryId = signal<number | null>(this.editing?.categoryId ?? null);
  protected readonly paid = signal(this.editing?.paid ?? false);
  /** While nobody picked the day it was settled, that day follows the due date. */
  private payDateIsSuggested = !this.editing?.payDate;
  protected readonly payDate = signal<IsoDate | null>(
    this.editing?.payDate ?? suggestedPayDate(this.dueDate()),
  );

  protected readonly repeats = signal(false);
  protected readonly frequency = signal<RecurrenceType>('monthly');
  protected readonly openEnded = signal(false);
  protected readonly count = signal(12);
  protected readonly splitTotal = signal(false);
  protected readonly scope = signal<SeriesScope>('single');

  protected readonly suggestions = signal<PatternSuggestion[]>([]);
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);

  protected readonly installment = computed(() => {
    const value = this.value();
    return this.repeats() && this.splitTotal() && !this.openEnded() && value && this.count() > 1
      ? roundCents(value / this.count())
      : null;
  });

  private suggestionTimer: ReturnType<typeof setTimeout> | undefined;

  protected describe(text: string): void {
    this.text.set(text);
    clearTimeout(this.suggestionTimer);
    if (text.trim().length < 2) {
      this.suggestions.set([]);
      return;
    }
    this.suggestionTimer = setTimeout(async () => {
      const found = await this.entries.suggestions(this.type, text.trim()).catch(() => []);
      if (this.text() === text) this.suggestions.set(found);
    }, SUGGESTION_DELAY);
  }

  /** Takes a description used before, with the category, account and value that went with it. */
  protected take(text: string): void {
    clearTimeout(this.suggestionTimer);
    const suggestion = this.suggestions().find((candidate) => candidate.text === text);
    this.suggestions.set([]);
    if (!suggestion) return;

    this.text.set(suggestion.text);
    this.categoryId.set(suggestion.categoryId);
    if (this.value() == null && suggestion.usualValue) this.value.set(suggestion.usualValue);
    // The account this description went to last time beats the guess, never a choice.
    if (this.accountId() === this.guessedAccountId && suggestion.lastAccountId) {
      const account = this.catalog.account(suggestion.lastAccountId);
      if (account?.active) this.pickAccount(account.id);
    }
  }

  protected pickAccount(accountId: number | null): void {
    this.accountId.set(accountId);
    if (this.dateIsSuggested) this.due(this.suggestedDate());
  }

  protected pickDate(date: IsoDate | null): void {
    this.dateIsSuggested = false;
    this.due(date);
  }

  protected pickPayDate(date: IsoDate | null): void {
    this.payDateIsSuggested = false;
    this.payDate.set(date);
  }

  private due(date: IsoDate | null): void {
    this.dueDate.set(date);
    if (this.payDateIsSuggested) this.payDate.set(suggestedPayDate(date));
  }

  /** Today, or the day the screen in view points to; on a card, the invoice the purchase goes to. */
  private suggestedDate(): IsoDate {
    const account = this.catalog.account(this.accountId());
    const card =
      account?.type === 'creditCard' && account.dueDay
        ? { dueDay: account.dueDay, closingDay: account.closingDay }
        : null;
    return suggestedDate(this.draft.range, card);
  }

  protected async save(): Promise<void> {
    const value = this.value();
    const accountId = this.accountId();
    const dueDate = this.dueDate();
    const missing = this.missingFields();
    if (!value || accountId == null || !dueDate || Object.keys(missing).length > 0) {
      this.failure.set(new ApiError(400, '', 'validation', missing));
      return;
    }

    this.busy.set(true);
    this.failure.set(null);
    try {
      await this.send(accountId, value, dueDate);
      this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    if (!this.editing) return;
    const key = this.scope() === 'future' ? 'entries.confirmDeleteSeries' : 'entries.confirmDelete';
    if (!(await this.confirm.ask(key, { text: this.editing.text }))) return;

    this.busy.set(true);
    try {
      await this.entries.remove(this.editing.id, this.scope());
      this.notifier.done('entries.deleted');
      this.reference.close(true);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected close(): void {
    this.reference.close(false);
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }

  private async send(accountId: number, value: number, dueDate: IsoDate): Promise<void> {
    const input: EntryInput = {
      type: this.type,
      text: this.text().trim(),
      value,
      dueDate,
      accountId,
      categoryId: this.categoryId(),
      paid: this.paid(),
      payDate: this.paid() ? (this.payDate() ?? dueDate) : null,
      recurrence:
        !this.editing && this.repeats()
          ? {
              type: this.frequency(),
              count: this.openEnded() ? 0 : this.count(),
              splitTotal: this.splitTotal() && !this.openEnded(),
            }
          : null,
    };
    if (this.editing) await this.entries.update(this.editing.id, input, this.scope());
    else await this.entries.create(input);
    if (!this.editing) this.lastAccount.remember(accountId);
    this.notifier.done(this.editing ? 'entries.saved' : 'entries.created');
  }

  private missingFields(): Record<string, string[]> {
    const required = [this.i18n.translate('common.required')];
    const value = this.value();
    return {
      ...(value && value > 0 ? {} : { value: required }),
      ...(this.accountId() == null ? { accountId: required } : {}),
      ...(this.dueDate() ? {} : { dueDate: required }),
      ...(this.text().trim() ? {} : { text: required }),
    };
  }
}
