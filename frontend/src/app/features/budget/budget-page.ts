import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, Params, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { BudgetsApi } from '../../core/api/ledger.api';
import { Budget, BudgetLine } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { DateRange, rangeFromParams, toWholeMonths } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Autofocus } from '../../shared/autofocus';
import { Icon } from '../../shared/icon';
import { RowAction, RowActions } from '../../shared/row-actions';
import { LoadState } from '../../shared/load-state';
import { MoneyInput } from '../../shared/money-input';
import { PeriodPicker } from '../../shared/period-picker';
import { CategoryPicker } from '../../shared/pickers/ledger-pickers';
import { STATEMENT_PATH, statementParams } from '../entries/statement-link';

const AVERAGE: RowAction<'average'> = {
  id: 'average',
  icon: 'sparkles',
  label: 'budget.useAverage',
};
const REMOVE: RowAction<'remove'> = { id: 'remove', icon: 'close', label: 'budget.remove' };

/**
 * A ceiling per category for each month, set against what was actually spent under it. Over a
 * longer period every ceiling counts once per month, and is read, not changed.
 */
@Component({
  selector: 'fcf-budget-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    NgTemplateOutlet,
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    CategoryPicker,
    MatTooltipModule,
    TranslocoDirective,
    Autofocus,
    Icon,
    LoadState,
    MoneyInput,
    PeriodPicker,
    RowActions,
  ],
  templateUrl: './budget-page.html',
  styleUrl: './budget-page.scss',
})
export class BudgetPage {
  private readonly api = inject(BudgetsApi);
  private readonly notifier = inject(Notifier);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly statement = STATEMENT_PATH;

  protected readonly range = signal<DateRange>(
    toWholeMonths(rangeFromParams(inject(ActivatedRoute).snapshot.queryParamMap)),
  );
  protected readonly budget = new Loadable<Budget>();
  /**
   * A ceiling is the one of a month: it is typed where the screen shows a month, and where it
   * shows more the numbers are those ceilings added up.
   */
  protected readonly canEdit = computed(
    () => this.session.canEdit() && (this.budget.value()?.months ?? 1) === 1,
  );

  /** The line whose ceiling is being typed, and the value in the field. */
  protected readonly editing = signal<number | null>(null);
  protected readonly editValue = signal<number | null>(null);

  protected readonly newCategoryId = signal<number | null>(null);
  protected readonly newValue = signal<number | null>(null);

  /** Lines with a ceiling, and the expense groups in use that still have none. */
  protected readonly planned = computed(() =>
    (this.budget.value()?.lines ?? []).filter((line) => line.budget > 0),
  );
  protected readonly suggested = computed(() =>
    (this.budget.value()?.lines ?? []).filter((line) => line.budget === 0),
  );

  /** Expense categories that have no ceiling yet. */
  protected readonly available = computed(() => {
    const taken = new Set(this.planned().map((line) => line.categoryId));
    return this.catalog
      .expenseCategories()
      .filter((category) => !taken.has(category.id))
      .map((category) => category.id);
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const { from, to } = this.range();
      untracked(() => void this.budget.load(() => this.api.period(from, to)));
    });
  }

  /** The statement of the same period, narrowed to the category of a line. */
  protected entriesOf(line: { categoryId: number }): Params {
    return statementParams({ range: this.range(), categoryIds: [line.categoryId] });
  }

  protected reload(): Promise<void> {
    const { from, to } = this.range();
    return this.budget.load(() => this.api.period(from, to));
  }

  protected state(line: { ratio: number }): 'critical' | 'warning' | '' {
    return line.ratio > 1 ? 'critical' : line.ratio >= 0.85 ? 'warning' : '';
  }

  protected startEditing(line: BudgetLine): void {
    if (!this.canEdit()) return;
    this.editing.set(line.categoryId);
    this.editValue.set(line.budget || null);
  }

  /** A field left empty takes the ceiling away, as the button that removes it does. */
  protected async saveEditing(line: BudgetLine): Promise<void> {
    // Enter closes the field, which then loses focus: only the first of the two events saves.
    if (this.editing() !== line.categoryId) return;
    const value = this.editValue() ?? 0;
    this.editing.set(null);
    if (value === line.budget) return;
    await this.set(line.categoryId, value > 0 ? value : null);
  }

  /** What a line offers besides typing its ceiling: only what applies to it. */
  protected actionsOf(line: BudgetLine): RowAction<'average' | 'remove'>[] {
    return [...(line.average > 0 ? [AVERAGE] : []), ...(line.budget > 0 ? [REMOVE] : [])];
  }

  protected act(action: 'average' | 'remove', line: BudgetLine): void {
    void (action === 'average' ? this.useAverage(line) : this.remove(line));
  }

  protected useAverage(line: BudgetLine): Promise<void> {
    return this.set(line.categoryId, Math.ceil(line.average / 10) * 10);
  }

  protected async add(): Promise<void> {
    const categoryId = this.newCategoryId();
    const value = this.newValue();
    if (categoryId == null || !value || value <= 0) return;
    await this.set(categoryId, value);
    this.newCategoryId.set(null);
    this.newValue.set(null);
  }

  protected remove(line: BudgetLine): Promise<void> {
    return this.set(line.categoryId, null);
  }

  private async set(categoryId: number, value: number | null): Promise<void> {
    try {
      await this.api.set(categoryId, value);
      await this.reload();
      this.notifier.done(value == null ? 'budget.removed' : 'budget.saved');
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
