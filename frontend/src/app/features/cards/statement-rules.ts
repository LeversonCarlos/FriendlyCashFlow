import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { StatementLine, StatementRule } from '../../core/api/cards.api';
import { EntryType, PatternSuggestion } from '../../core/api/models';
import { fromIso } from '../../core/format/dates';
import { Preferences } from '../../core/preferences';
import { DescriptionField } from '../../shared/forms/description-field';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { CategoryPicker } from '../../shared/pickers/ledger-pickers';
import { WEEK, dayNames, daysText } from './week-days';

/** The rule that answers for a line of the statement: the first one that is for its value and its day. */
export function ruleFor(rules: readonly StatementRule[], line: StatementLine): number {
  const value = Math.abs(line.amount);
  const day = fromIso(line.date).getDay();
  return rules.findIndex(
    (rule) =>
      rule.days.includes(day) &&
      value >= (rule.minValue ?? 0) &&
      value <= (rule.maxValue ?? Infinity),
  );
}

/**
 * What a description of the statement means, one rule per line, changed right there. The rule
 * that answers for the line being looked at is the one with the outline.
 */
@Component({
  selector: 'fcf-statement-rules',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoDirective,
    CategoryPicker,
    DescriptionField,
    Icon,
    MoneyInput,
  ],
  templateUrl: './statement-rules.html',
  styleUrl: './statement-rules.scss',
})
export class StatementRules {
  private readonly i18n = inject(TranslocoService);
  private readonly language = inject(Preferences).language;

  readonly rules = model.required<StatementRule[]>();
  readonly line = input.required<StatementLine>();
  readonly type = input.required<EntryType>();
  /** What a new rule starts with: the description and the category of the entry. */
  readonly start = input.required<Pick<StatementRule, 'text' | 'categoryId'>>();
  /** What is wrong with a rule, by its position. */
  readonly errorOf = input<(index: number) => string | null>(() => null);

  protected readonly week = WEEK;
  protected readonly dayNames = computed(() => dayNames(this.language(), 'long'));
  private readonly shortNames = computed(() => dayNames(this.language(), 'short'));

  protected readonly inUse = computed(() => ruleFor(this.rules(), this.line()));

  /** The days of a rule in the few words its field has room for. */
  protected daysOf({ days }: StatementRule): string {
    if (days.length === WEEK.length) return this.i18n.translate('cards.rules.everyDay');
    return daysText(days, this.shortNames(), (from, to) =>
      this.i18n.translate('cards.rules.run', { from, to }),
    );
  }

  protected change(index: number, change: Partial<StatementRule>): void {
    this.rules.update((rules) =>
      rules.map((rule, position) => (position === index ? { ...rule, ...change } : rule)),
    );
  }

  /** A description used before brings its category, as it does in the form of an entry. */
  protected take(index: number, suggestion: PatternSuggestion): void {
    this.change(index, { text: suggestion.text, categoryId: suggestion.categoryId });
  }

  protected remove(index: number): void {
    this.rules.update((rules) => rules.filter((_, position) => position !== index));
  }

  protected add(): void {
    this.rules.update((rules) => [
      ...rules,
      { minValue: null, maxValue: null, days: [...WEEK], ...this.start() },
    ]);
  }
}
