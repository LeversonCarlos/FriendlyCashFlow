import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { EntriesApi } from '../../core/api/ledger.api';
import { BulkChanges, BulkResult, Entry, EntryType, IsoDate } from '../../core/api/models';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { DateField } from '../../shared/forms/date-field';
import { Icon } from '../../shared/icon';
import { AccountPicker, CategoryPicker } from '../../shared/pickers/ledger-pickers';

type DateChange = 'set' | 'shift';
type TextChange = 'replace' | 'set';
type Settlement = 'paid' | 'pending';

/**
 * Changes many entries at once. Each block is one kind of change and only the ticked blocks are
 * applied, so the same form serves "move these to another account" and "raise these by 5%".
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoDirective,
    AccountPicker,
    CategoryPicker,
    DateField,
    Icon,
  ],
  templateUrl: './bulk-edit-dialog.html',
  styleUrl: './bulk-edit-dialog.scss',
})
export class BulkEditDialog {
  private readonly reference = inject(MatDialogRef<BulkEditDialog, BulkResult>);
  private readonly api = inject(EntriesApi);
  protected readonly data = inject<{ ids: number[]; sample: Entry[] }>(MAT_DIALOG_DATA);
  protected readonly fmt = inject(Formatter);

  protected readonly changeCategory = signal(false);
  protected readonly categoryId = signal<number | null>(null);

  protected readonly changeAccount = signal(false);
  protected readonly accountId = signal<number | null>(null);

  protected readonly changeSettlement = signal(false);
  protected readonly settlement = signal<Settlement>('paid');
  protected readonly payDate = signal<IsoDate | null>(null);

  protected readonly changeDate = signal(false);
  protected readonly dateChange = signal<DateChange>('shift');
  protected readonly dueDate = signal<IsoDate | null>(today());
  protected readonly shiftMonths = signal(1);
  protected readonly shiftDays = signal(0);

  protected readonly changeText = signal(false);
  protected readonly textChange = signal<TextChange>('replace');
  protected readonly findText = signal('');
  protected readonly replaceText = signal('');
  protected readonly text = signal('');

  protected readonly changeValue = signal(false);
  protected readonly percent = signal<number | null>(null);

  protected readonly busy = signal(false);
  protected readonly failure = signal<string | null>(null);

  /** The type the ticked entries share; none when income and expenses are mixed. */
  protected readonly commonType = this.typeInCommon();
  protected readonly hasTransfers = this.data.sample.some((entry) => entry.transferId);

  protected readonly changes = computed<BulkChanges | null>(() => {
    const changes: BulkChanges = {};
    if (this.changeCategory()) {
      if (this.categoryId() === null) changes.clearCategory = true;
      else changes.categoryId = this.categoryId();
    }
    if (this.changeAccount() && this.accountId() !== null) changes.accountId = this.accountId();
    if (this.changeSettlement()) {
      changes.paid = this.settlement() === 'paid';
      if (changes.paid && this.payDate()) changes.payDate = this.payDate();
    }
    if (this.changeDate()) {
      if (this.dateChange() === 'set') changes.dueDate = this.dueDate() ?? undefined;
      else {
        if (this.shiftMonths()) changes.shiftMonths = this.shiftMonths();
        if (this.shiftDays()) changes.shiftDays = this.shiftDays();
      }
    }
    if (this.changeText()) {
      if (this.textChange() === 'set' && this.text().trim()) changes.text = this.text().trim();
      if (this.textChange() === 'replace' && this.findText()) {
        changes.findText = this.findText();
        changes.replaceText = this.replaceText();
      }
    }
    const percent = this.percent();
    if (this.changeValue() && percent && percent > -100) changes.valueFactor = 1 + percent / 100;
    return Object.keys(changes).length > 0 ? changes : null;
  });

  /** What the first ticked entry will look like, so the effect of the form is seen before applying. */
  protected readonly preview = computed(() => {
    const entry = this.data.sample[0];
    const changes = this.changes();
    if (!entry || !changes) return null;
    const text =
      changes.text ??
      (changes.findText
        ? this.replaceIn(entry.text, changes.findText, changes.replaceText ?? '')
        : entry.text);
    const value = changes.valueFactor ? roundCents(entry.value * changes.valueFactor) : entry.value;
    return text !== entry.text || value !== entry.value ? { before: entry, text, value } : null;
  });

  protected async apply(): Promise<void> {
    const changes = this.changes();
    if (!changes) return;
    this.busy.set(true);
    this.failure.set(null);
    try {
      this.reference.close(await this.api.bulkUpdate(this.data.ids, changes));
    } catch (error) {
      this.failure.set(error instanceof ApiError ? error.message : String(error));
    } finally {
      this.busy.set(false);
    }
  }

  private typeInCommon(): EntryType | null {
    const types = new Set(
      this.data.sample.filter((entry) => !entry.transferId).map((entry) => entry.type),
    );
    return types.size === 1 ? [...types][0] : null;
  }

  /** Every occurrence, whatever the case: the same rule the API applies. */
  private replaceIn(text: string, find: string, replacement: string): string {
    const pattern = new RegExp(find.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'), 'gi');
    return text.replace(pattern, () => replacement);
  }
}
