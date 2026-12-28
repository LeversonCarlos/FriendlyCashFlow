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
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { BudgetsApi } from '../../core/api/ledger.api';
import { Budget, BudgetLine } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { YearMonth, currentMonth, firstDay, lastDay, parseMonthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Autofocus } from '../../shared/autofocus';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MoneyInput } from '../../shared/money-input';
import { MonthPicker } from '../../shared/month-picker';
import { CategoryPicker } from '../../shared/pickers/ledger-pickers';

/** A ceiling per category for the month, set against what was actually spent under it. */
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
    MonthPicker,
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

  protected readonly month = signal<YearMonth>(
    parseMonthKey(inject(ActivatedRoute).snapshot.queryParamMap.get('m')) ?? currentMonth(),
  );
  protected readonly budget = new Loadable<Budget>();
  protected readonly period = computed(() => ({
    from: firstDay(this.month()),
    to: lastDay(this.month()),
  }));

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
      const month = this.month();
      untracked(() => void this.budget.load(() => this.api.get(month)));
    });
  }

  protected reload(): Promise<void> {
    return this.budget.load(() => this.api.get(this.month()));
  }

  protected state(line: { ratio: number }): 'critical' | 'warning' | '' {
    return line.ratio > 1 ? 'critical' : line.ratio >= 0.85 ? 'warning' : '';
  }

  protected startEditing(line: BudgetLine): void {
    if (!this.session.canEdit()) return;
    this.editing.set(line.categoryId);
    this.editValue.set(line.budget || null);
  }

  protected async saveEditing(line: BudgetLine): Promise<void> {
    // Enter closes the field, which then loses focus: only the first of the two events saves.
    if (this.editing() !== line.categoryId) return;
    const value = this.editValue();
    this.editing.set(null);
    if (value == null || value === line.budget) return;
    await this.set(line.categoryId, value > 0 ? value : null);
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
