import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { ChoiceFilter, injectChoices } from '../../shared/pickers/choice';
import { IsoDate } from '../../core/api/models';
import { YearMonth, monthKey, monthOf } from '../../core/format/dates';
import { DateRange, toWholeMonths, wholeMonths } from '../../core/format/ranges';

export const GROUPINGS = ['month', 'year', 'monthOfYear'] as const;
export type Grouping = (typeof GROUPINGS)[number];

const ONE_YEAR = 12;
const READABLE = 24;

const monthsOf = (range: DateRange): number => wholeMonths(toWholeMonths(range)) ?? 0;

export const canGroup = (range: DateRange): boolean => monthsOf(range) > ONE_YEAR;

export function groupingOf(range: DateRange, chosen: Grouping | null): Grouping {
  if (!canGroup(range)) return 'month';
  return chosen ?? (monthsOf(range) > READABLE ? 'year' : 'month');
}

export interface Slot {
  key: string;
  year: number | null;
  month: number | null;
  at: number[];
}

export function slotsOf(
  months: readonly YearMonth[],
  grouping: Grouping,
  average: { from: IsoDate; to: IsoDate },
): Slot[] {
  const slots = new Map<string, Slot>();
  const [first, last] = [monthKey(monthOf(average.from)), monthKey(monthOf(average.to))];
  months.forEach((month, index) => {
    const position = monthKey(month);
    if (grouping === 'monthOfYear' && (position < first || position > last)) return;
    const year = grouping === 'monthOfYear' ? null : month.year;
    const ofYear = grouping === 'year' ? null : month.month;
    const key = `${year ?? ''}-${ofYear ?? ''}`;
    const slot = slots.get(key) ?? { key, year, month: ofYear, at: [] };
    slot.at.push(index);
    slots.set(key, slot);
  });
  const found = [...slots.values()];
  return grouping === 'monthOfYear' ? found.sort((a, b) => (a.month ?? 0) - (b.month ?? 0)) : found;
}

const cents = (value: number): number => Math.round(value * 100) / 100;

export function amountIn(slot: Slot, values: readonly number[], grouping: Grouping): number {
  const sum = slot.at.reduce((total, index) => total + values[index], 0);
  return cents(grouping === 'monthOfYear' ? sum / slot.at.length : sum);
}

export function medianIn(slot: Slot, values: readonly number[]): number {
  const sorted = slot.at.map((index) => values[index]).sort((a, b) => a - b);
  const middle = Math.floor(sorted.length / 2);
  return cents(sorted.length % 2 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2);
}

@Component({
  selector: 'fcf-grouping',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ChoiceFilter, TranslocoDirective],
  styles: `
    :host:empty {
      display: none;
    }
  `,
  template: `
    @if (offered()) {
      <fcf-choice
        *transloco="let t"
        [label]="t('reports.grouping.label')"
        [options]="options()"
        [filters]="false"
        [value]="value()"
        (valueChange)="chosen.emit($event)"
      />
    }
  `,
})
export class GroupingPicker {
  readonly range = input.required<DateRange>();
  readonly value = input.required<Grouping>();
  readonly words = input('reports.');
  readonly chosen = output<Grouping>();

  private readonly choices = injectChoices();
  protected readonly options = computed(() =>
    this.choices(GROUPINGS.map((way) => [way, this.words() + 'grouping.' + way] as const)),
  );
  protected readonly offered = computed(() => canGroup(this.range()));
}
