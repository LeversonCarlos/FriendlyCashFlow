import { Injectable, inject } from '@angular/core';
import { EChartsCoreOption } from 'echarts/core';
import { YearMonth } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { Series, cartesian } from '../../shared/charts/options';
import { Slot } from './grouping';

/** Draws the charts of the reports with the money format and the colours in use. */
@Injectable({ providedIn: 'root' })
export class ReportCharts {
  private readonly fmt = inject(Formatter);
  private readonly theme = inject(ChartTheme);

  /** Columns and lines over any axis: years, months of the year, categories. */
  over(categories: string[], bars: Series[], lines: Series[] = []): EChartsCoreOption {
    return cartesian(
      {
        categories,
        bars,
        lines,
        money: (value) => this.fmt.money(value),
        compact: (value) => this.fmt.compact(value),
      },
      this.theme.colors(),
    );
  }

  /** The same, over a run of months; January carries the year when the run crosses one. */
  overMonths(months: YearMonth[], bars: Series[], lines: Series[] = []): EChartsCoreOption {
    return this.over(
      months.map((month) => this.monthOn(month, months)),
      bars,
      lines,
    );
  }

  /** What a column is called at the start of a line: "Março de 2026", "2026", "Março". */
  nameOf(slot: Slot): string {
    if (slot.month === null) return String(slot.year);
    if (slot.year === null) return this.fmt.monthName(slot.month);
    return this.fmt.monthCell({ year: slot.year, month: slot.month });
  }

  /** The same on an axis or at the head of a narrow column. */
  shortNameOf(slot: Slot, months: readonly YearMonth[]): string {
    if (slot.month === null) return String(slot.year);
    if (slot.year === null) return this.fmt.monthShort({ year: 2000, month: slot.month });
    return this.monthOn({ year: slot.year, month: slot.month }, months);
  }

  private monthOn(month: YearMonth, months: readonly YearMonth[]): string {
    const crossesYears = months[0].year !== months[months.length - 1].year;
    return this.fmt.monthShort(month, crossesYears && month.month === 1);
  }
}
