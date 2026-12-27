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
import { EntriesApi, TransfersApi } from '../../core/api/ledger.api';
import {
  EntryInput,
  EntryType,
  PatternSuggestion,
  RecurrenceType,
  SeriesScope,
} from '../../core/api/models';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { EntryDraft, EntryKind } from './entry-editor';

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
 * The form for an expense, an income or a transfer. Typing the description suggests what was
 * used before and fills in category, account and value, so a usual bill takes a few keystrokes.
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
    Icon,
    MoneyInput,
  ],
  templateUrl: './entry-dialog.html',
  styleUrl: './entry-dialog.scss',
})
export class EntryDialog {
  private readonly reference = inject(MatDialogRef<EntryDialog, boolean>);
  private readonly draft = inject<EntryDraft>(MAT_DIALOG_DATA);
  private readonly entries = inject(EntriesApi);
  private readonly transfers = inject(TransfersApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly i18n = inject(TranslocoService);
  protected readonly catalog = inject(Catalog);
  protected readonly fmt = inject(Formatter);

  protected readonly editing = this.draft.entry ?? null;
  protected readonly inSeries = !!this.editing?.recurrenceId;
  protected readonly frequencies = FREQUENCIES;

  protected readonly kind = signal<EntryKind>(
    this.editing
      ? this.editing.transferId
        ? 'transfer'
        : this.editing.type
      : (this.draft.kind ?? 'expense'),
  );
  protected readonly text = signal(this.editing?.text ?? '');
  protected readonly value = signal<number | null>(this.editing?.value ?? null);
  protected readonly dueDate = signal(this.editing?.dueDate ?? this.draft.date ?? today());
  protected readonly accountId = signal<number | null>(
    this.editing?.accountId ?? this.draft.accountId ?? this.catalog.activeAccounts()[0]?.id ?? null,
  );
  protected readonly categoryId = signal<number | null>(this.editing?.categoryId ?? null);
  protected readonly paid = signal(this.editing?.paid ?? false);
  protected readonly payDate = signal(this.editing?.payDate ?? today());

  protected readonly toAccountId = signal<number | null>(null);

  protected readonly repeats = signal(false);
  protected readonly frequency = signal<RecurrenceType>('monthly');
  protected readonly openEnded = signal(false);
  protected readonly count = signal(12);
  protected readonly splitTotal = signal(false);
  protected readonly scope = signal<SeriesScope>('single');

  protected readonly suggestions = signal<PatternSuggestion[]>([]);
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);
  protected readonly savedCount = signal(0);

  protected readonly isTransfer = computed(() => this.kind() === 'transfer');
  protected readonly categories = computed(() =>
    this.isTransfer() ? [] : this.catalog.categoriesOf(this.kind() as EntryType),
  );
  /** Accounts that can be chosen: the active ones, plus the one already on the entry. */
  protected readonly accounts = computed(() =>
    this.catalog
      .accounts()
      .filter((account) => account.active || account.id === this.editing?.accountId),
  );
  protected readonly installment = computed(() => {
    const value = this.value();
    return this.repeats() && this.splitTotal() && !this.openEnded() && value && this.count() > 1
      ? roundCents(value / this.count())
      : null;
  });

  private suggestionTimer: ReturnType<typeof setTimeout> | undefined;
  private transferId = this.editing?.transferId ?? null;

  constructor() {
    if (this.transferId) void this.loadTransfer(this.transferId);
  }

  protected chooseKind(kind: EntryKind): void {
    if (this.editing || kind === this.kind()) return;
    this.kind.set(kind);
    this.categoryId.set(null);
    this.suggestions.set([]);
    if (kind === 'transfer') this.paid.set(true);
  }

  protected describe(text: string): void {
    this.text.set(text);
    clearTimeout(this.suggestionTimer);
    if (this.isTransfer() || text.trim().length < 2) {
      this.suggestions.set([]);
      return;
    }
    this.suggestionTimer = setTimeout(async () => {
      const found = await this.entries
        .suggestions(this.kind() as EntryType, text.trim())
        .catch(() => []);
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
    if (this.value() == null && suggestion.lastValue) this.value.set(suggestion.lastValue);
    if (!this.editing && this.draft.accountId == null && suggestion.lastAccountId) {
      const account = this.catalog.account(suggestion.lastAccountId);
      if (account?.active) this.accountId.set(account.id);
    }
  }

  protected async save(another = false): Promise<void> {
    const value = this.value();
    const accountId = this.accountId();
    const missing = this.missingFields();
    if (!value || accountId == null || Object.keys(missing).length > 0) {
      this.failure.set(new ApiError(400, '', 'validation', missing));
      return;
    }

    this.busy.set(true);
    this.failure.set(null);
    try {
      if (this.isTransfer()) await this.saveTransfer(accountId, value);
      else await this.saveEntry(accountId, value);

      this.savedCount.update((saved) => saved + 1);
      if (another) this.startNext();
      else this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    if (!this.editing) return;
    const key = this.transferId
      ? 'entries.confirmDeleteTransfer'
      : this.scope() === 'future'
        ? 'entries.confirmDeleteSeries'
        : 'entries.confirmDelete';
    if (!(await this.confirm.ask(key, { text: this.editing.text }))) return;

    this.busy.set(true);
    try {
      if (this.transferId) await this.transfers.remove(this.transferId);
      else await this.entries.remove(this.editing.id, this.scope());
      this.notifier.done('entries.deleted');
      this.reference.close(true);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected close(): void {
    this.reference.close(this.savedCount() > 0);
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }

  private async saveEntry(accountId: number, value: number): Promise<void> {
    const input: EntryInput = {
      type: this.kind() as EntryType,
      text: this.text().trim(),
      value,
      dueDate: this.dueDate(),
      accountId,
      categoryId: this.categoryId(),
      paid: this.paid(),
      payDate: this.paid() ? this.payDate() : null,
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
    this.notifier.done(this.editing ? 'entries.saved' : 'entries.created');
  }

  private async saveTransfer(fromAccountId: number, value: number): Promise<void> {
    const input = {
      fromAccountId,
      toAccountId: this.toAccountId() ?? 0,
      value,
      date: this.dueDate(),
    };
    if (this.transferId) await this.transfers.update(this.transferId, input);
    else await this.transfers.create(input);
    this.notifier.done(this.transferId ? 'entries.saved' : 'entries.transferCreated');
  }

  private async loadTransfer(id: string): Promise<void> {
    this.busy.set(true);
    try {
      const transfer = await this.transfers.get(id);
      this.accountId.set(transfer.fromAccountId);
      this.toAccountId.set(transfer.toAccountId);
      this.value.set(transfer.value);
      this.dueDate.set(transfer.date);
    } catch (error) {
      this.notifier.failed(error);
      this.reference.close(false);
    } finally {
      this.busy.set(false);
    }
  }

  /** Keeps date and account, the things that repeat when typing in a pile of receipts. */
  private startNext(): void {
    this.text.set('');
    this.value.set(null);
    this.categoryId.set(null);
    this.repeats.set(false);
    this.suggestions.set([]);
  }

  private missingFields(): Record<string, string[]> {
    const required = [this.i18n.translate('common.required')];
    const value = this.value();
    return {
      ...(value && value > 0 ? {} : { value: required }),
      ...(this.accountId() == null ? { accountId: required } : {}),
      ...(this.isTransfer() || this.text().trim() ? {} : { text: required }),
      ...(this.isTransfer() && this.toAccountId() == null ? { toAccountId: required } : {}),
    };
  }
}
