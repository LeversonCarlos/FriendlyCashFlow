import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { CardsApi, StatementRule } from '../../core/api/cards.api';
import { Entry } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { Notifier } from '../../core/notifier';
import { DescriptionField } from '../../shared/forms/description-field';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { CategoryPicker } from '../../shared/pickers/ledger-pickers';
import { CheckRow, Standing, sectionOf, standingOf } from './check-rows';
import { StatementRules } from './statement-rules';

export interface CheckEntryData {
  row: CheckRow;
  /** For a doubtful line, the entries it can be. */
  choices: Entry[];
}

/** Which entry the line is and how it ends up; no standing takes it out of the invoice, or leaves it out. */
export interface CheckEntryResult {
  entry: Entry | null;
  after: Standing | null;
}

/** What the button at the left does, and what it is called, in each part of the check. */
const ASIDE = {
  changed: 'cards.check.keep',
  new: 'cards.check.skip',
  removed: 'cards.check.stay',
  same: null,
  elsewhere: null,
} as const;

/** Stands for "none of these entries" in the list of a doubtful line. */
const NONE = 0;

/**
 * One line of the invoice check, opened to be changed: the entry as it will be recorded, in the
 * form of an entry, and the rules of the description the statement gave it. The rules are saved
 * right here and are for the next statements; the entry waits for the whole check.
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
    MatSelectModule,
    TranslocoDirective,
    CategoryPicker,
    DescriptionField,
    Icon,
    MoneyInput,
    StatementRules,
  ],
  templateUrl: './check-entry-dialog.html',
  styleUrl: './check-entry-dialog.scss',
  host: { '[class.income]': 'income' },
})
export class CheckEntryDialog {
  private readonly reference = inject(MatDialogRef<CheckEntryDialog, CheckEntryResult>);
  private readonly api = inject(CardsApi);
  private readonly notifier = inject(Notifier);
  private readonly i18n = inject(TranslocoService);
  protected readonly data = inject<CheckEntryData>(MAT_DIALOG_DATA);
  protected readonly fmt = inject(Formatter);

  protected readonly row = this.data.row;
  protected readonly line = this.row.line;
  protected readonly income = this.row.type === 'income';
  protected readonly none = NONE;
  protected readonly section = sectionOf(this.row);
  /** An entry kept although the statement does not have it can still go. */
  protected readonly aside =
    this.section === 'same' && !this.line ? 'cards.check.remove' : ASIDE[this.section];

  protected readonly entryId = signal(this.row.entry?.id ?? NONE);
  private readonly entry = computed(
    () =>
      [this.row.entry, ...this.data.choices].find((entry) => entry?.id === this.entryId()) ?? null,
  );

  private readonly initial = this.standing(this.row.entry);
  protected readonly text = signal<string | null>(this.initial.text);
  protected readonly value = signal<number | null>(this.initial.value);
  protected readonly categoryId = signal(this.initial.categoryId);
  protected readonly paid = signal(this.initial.paid);

  /** Absent until they arrive, and for an entry the statement says nothing about. */
  protected readonly rules = signal<StatementRule[] | null>(null);
  private recorded = '';
  protected readonly start = computed(() => ({
    text: this.text() ?? '',
    categoryId: this.categoryId(),
  }));

  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);
  /** The API points at a rule or at one of its fields; either way it is said under the rule. */
  protected readonly ruleError = computed(() => {
    const failure = this.failure();
    return (index: number) => {
      const field = `rules[${index}]`;
      const names = ['', '.text', '.days', '.minValue', '.maxValue', '.categoryId'];
      return names.map((name) => failure?.field(field + name)).find(Boolean) ?? null;
    };
  });

  constructor() {
    if (!this.line) return;
    void this.api
      .rules(this.line.description, this.row.type)
      .then((rules) => {
        this.recorded = JSON.stringify(rules);
        this.rules.set(rules);
      })
      .catch((error: unknown) => this.notifier.failed(error));
  }

  /** The line is said to be another entry: the form starts again from that one. */
  protected pick(id: number): void {
    this.entryId.set(id);
    const { text, value, categoryId } = this.standing(this.entry());
    this.text.set(text);
    this.value.set(value);
    this.categoryId.set(categoryId);
    this.paid.set(true);
  }

  protected changeRules(rules: StatementRule[]): void {
    this.rules.set(rules);
    this.failure.set(null);
  }

  protected async save(): Promise<void> {
    const text = this.text()?.trim();
    const value = this.value();
    if (!text || !value) {
      const required = [this.i18n.translate('common.required')];
      this.failure.set(
        new ApiError(400, '', 'validation', {
          ...(text ? {} : { text: required }),
          ...(value ? {} : { value: required }),
        }),
      );
      return;
    }
    if (!(await this.saveRules())) return;
    this.reference.close({
      entry: this.entry(),
      after: { text, value, categoryId: this.categoryId(), paid: this.paid() },
    });
  }

  /** Turns the suggestion down: what is there stays there, and what is not there is not recorded. */
  protected setAside(): void {
    const { entry } = this.row;
    const leaves = this.section === 'same';
    this.reference.close({ entry, after: entry && !leaves ? standingOf(entry) : null });
  }

  protected close(): void {
    this.reference.close();
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }

  /** @returns False when there is something to fix, said under the rule it is about. */
  private async saveRules(): Promise<boolean> {
    const rules = this.rules();
    // Untouched, they stay as they were: rules that were only learned go on learning.
    if (!this.line || !rules || JSON.stringify(rules) === this.recorded) return true;

    this.busy.set(true);
    this.failure.set(null);
    try {
      await this.api.saveRules(this.line.description, this.row.type, rules);
      return true;
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  /** Where the form starts for an entry: how the row leaves it, how it is, or what was suggested. */
  private standing(entry: Entry | null): Standing {
    const { after, suggested } = this.row;
    if (entry?.id === this.row.entry?.id && after) return after;
    if (entry) return standingOf(entry);
    return suggested ?? { text: '', value: 0, categoryId: null, paid: true };
  }
}
