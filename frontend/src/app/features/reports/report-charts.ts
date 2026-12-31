import { Injectable, inject } from '@angular/core';
import { EChartsCoreOption } from 'echarts/core';
import { YearMonth } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { Series, cartesian } from '../../shared/charts/options';
import { Slot } from './grouping';

@Injectable({ providedIn: 'root' })
export class ReportCharts {
  private readonly fmt = inject(Formatter);
  private readonly theme = inject(ChartTheme);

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

  overMonths(months: YearMonth[], bars: Series[], lines: Series[] = []): EChartsCoreOption {
    return this.over(
      months.map((month) => this.monthOn(month, months)),
      bars,
      lines,
    );
  }

  nameOf(slot: Slot): string {
    if (slot.month === null) return String(slot.year);
    if (slot.year === null) return this.fmt.monthName(slot.month);
    return this.fmt.monthCell({ year: slot.year, month: slot.month });
  }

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
