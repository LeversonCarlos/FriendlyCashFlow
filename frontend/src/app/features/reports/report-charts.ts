import { Injectable, inject } from '@angular/core';
import { EChartsCoreOption } from 'echarts/core';
import { YearMonth } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { Series, cartesian } from '../../shared/charts/options';

/** Draws the charts of the reports with the money format and the colours in use. */
@Injectable({ providedIn: 'root' })
export class ReportCharts {
  private readonly fmt = inject(Formatter);
  private readonly theme = inject(ChartTheme);

  /** Columns and lines over any axis: years, months of the year, categories. */
  over(
    categories: string[],
    bars: Series[],
    lines: Series[] = [],
    more: { marks?: Series[]; sublabels?: string[] } = {},
  ): EChartsCoreOption {
    return cartesian(
      {
        categories,
        bars,
        lines,
        ...more,
        money: (value) => this.fmt.money(value),
        compact: (value) => this.fmt.compact(value),
      },
      this.theme.colors(),
    );
  }

  /** The same, over a run of months; January carries the year when the run crosses one. */
  overMonths(months: YearMonth[], bars: Series[], lines: Series[] = []): EChartsCoreOption {
    const spansYears = new Set(months.map((month) => month.year)).size > 1;
    return this.over(
      months.map((month) => this.fmt.monthShort(month, spansYears && month.month === 1)),
      bars,
      lines,
    );
  }
}
