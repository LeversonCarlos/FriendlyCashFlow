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
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import {
  CashflowReport,
  CategoryReport,
  CategoryReportItem,
  Commitments,
  EntryType,
  NetWorthReport,
} from '../../core/api/models';
import { YearMonth, addMonths, currentMonth, firstDay, lastDay } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { Series, cartesian } from '../../shared/charts/options';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';

type Report = 'cashflow' | 'categories' | 'netWorth' | 'commitments';
type Period = 'last6' | 'last12' | 'last24' | 'thisYear' | 'lastYear';

const REPORTS: Report[] = ['cashflow', 'categories', 'netWorth', 'commitments'];
const PERIODS: Period[] = ['last6', 'last12', 'last24', 'thisYear', 'lastYear'];
/** Categories drawn on their own in the monthly chart; the rest are summed as "Other". */
const CHARTED_CATEGORIES = 5;

interface Crumb {
  id: number | null;
  text: string;
}

/** Four questions about the money: how it flowed, where it went, what is left and what is already committed. */
@Component({
  selector: 'fcf-reports-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatSelectModule,
    MatTooltipModule,
    TranslocoDirective,
    Chart,
    Icon,
    LoadState,
  ],
  templateUrl: './reports-page.html',
  styleUrl: './reports-page.scss',
})
export class ReportsPage {
  private readonly api = inject(InsightsApi);
  private readonly router = inject(Router);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly chartTheme = inject(ChartTheme);
  protected readonly fmt = inject(Formatter);

  protected readonly reports = REPORTS;
  protected readonly periods = PERIODS;
  protected readonly report = signal<Report>('cashflow');
  protected readonly period = signal<Period>('last12');
  protected readonly type = signal<EntryType>('expense');
  protected readonly trail = signal<Crumb[]>([]);
  protected readonly horizon = signal(12);

  protected readonly cashflow = new Loadable<CashflowReport>();
  protected readonly categories = new Loadable<CategoryReport>();
  protected readonly netWorth = new Loadable<NetWorthReport>();
  protected readonly commitments = new Loadable<Commitments>();

  protected readonly range = computed(() => {
    const now = currentMonth();
    const months: Record<Period, [YearMonth, YearMonth]> = {
      last6: [addMonths(now, -5), now],
      last12: [addMonths(now, -11), now],
      last24: [addMonths(now, -23), now],
      thisYear: [
        { year: now.year, month: 1 },
        { year: now.year, month: 12 },
      ],
      lastYear: [
        { year: now.year - 1, month: 1 },
        { year: now.year - 1, month: 12 },
      ],
    };
    const [from, to] = months[this.period()];
    return { from: firstDay(from), to: lastDay(to) };
  });

  protected readonly largestShare = computed(() =>
    Math.max(0.0001, ...(this.categories.value()?.items ?? []).map((item) => item.share)),
  );
  protected readonly latestNetWorth = computed(() => this.netWorth.value()?.months.at(-1) ?? null);

  protected readonly cashflowChart = computed(() => {
    const months = this.cashflow.value()?.months ?? [];
    return this.chart(months, [
      {
        name: this.translator.text('entries.income'),
        values: months.map((m) => m.income),
        color: 0,
      },
      {
        name: this.translator.text('entries.expense'),
        values: months.map((m) => m.expense),
        color: 1,
      },
    ]);
  });

  /** The largest categories month by month, stacked; the smaller ones become one "Other" segment. */
  protected readonly categoriesChart = computed(() => {
    const report = this.categories.value();
    const months = report?.months ?? [];
    const items = report?.items ?? [];
    const charted = items.slice(0, CHARTED_CATEGORIES);
    const others = items.slice(CHARTED_CATEGORIES);
    const bars: Series[] = charted.map((item, index) => ({
      name: item.text,
      values: item.monthly,
      color: index,
      stack: 'total',
    }));
    if (others.length > 0) {
      bars.push({
        name: this.translator.text('reports.otherCategories'),
        values: months.map((_, month) =>
          others.reduce((sum, item) => sum + item.monthly[month], 0),
        ),
        color: CHARTED_CATEGORIES,
        stack: 'total',
      });
    }
    return this.chart(months, bars);
  });

  protected readonly netWorthChart = computed(() => {
    const months = this.netWorth.value()?.months ?? [];
    return this.chart(
      months,
      [],
      [
        {
          name: this.translator.text('reports.balance'),
          values: months.map((m) => m.balance),
          color: 0,
        },
      ],
    );
  });

  protected readonly commitmentsChart = computed(() => {
    const months = this.commitments.value()?.months ?? [];
    return this.chart(
      months,
      [
        {
          name: this.translator.text('reports.installments'),
          values: months.map((m) => m.installments),
          color: 1,
          stack: 'out',
        },
        {
          name: this.translator.text('reports.fixed'),
          values: months.map((m) => m.fixed),
          color: 2,
          stack: 'out',
        },
        {
          name: this.translator.text('reports.oneOff'),
          values: months.map((m) => m.oneOff),
          color: 3,
          stack: 'out',
        },
      ],
      [
        {
          name: this.translator.text('reports.expectedIncome'),
          values: months.map((m) => m.income),
          color: 0,
        },
      ],
    );
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      // Everything the report on screen depends on.
      this.report();
      this.range();
      this.type();
      this.trail();
      this.horizon();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    switch (this.report()) {
      case 'cashflow':
        void this.cashflow.load(() => this.api.cashflow(from, to));
        break;
      case 'categories': {
        const parentId = this.trail().at(-1)?.id ?? null;
        void this.categories.load(() => this.api.categories(from, to, this.type(), parentId));
        break;
      }
      case 'netWorth':
        void this.netWorth.load(() => this.api.netWorth(from, to));
        break;
      case 'commitments':
        void this.commitments.load(() => this.api.commitments(this.horizon()));
        break;
    }
  }

  protected chooseType(type: EntryType): void {
    this.type.set(type);
    this.trail.set([]);
  }

  /** Opens a category to see what it is made of. */
  protected drill(item: CategoryReportItem): void {
    if (item.hasChildren && item.categoryId) {
      this.trail.update((trail) => [...trail, { id: item.categoryId!, text: item.text }]);
    }
  }

  protected climb(depth: number): void {
    this.trail.update((trail) => trail.slice(0, depth));
  }

  protected seeEntries(item: CategoryReportItem): void {
    const { from, to } = this.range();
    void this.router.navigate(['/entries'], {
      queryParams: {
        view: 'search',
        type: this.type(),
        from,
        to,
        ...(item.categoryId ? { category: item.categoryId } : { uncategorized: true }),
      },
    });
  }

  private chart(months: YearMonth[], bars: Series[], lines: Series[] = []) {
    const spansYears = new Set(months.map((month) => month.year)).size > 1;
    return cartesian(
      {
        categories: months.map((month) =>
          this.fmt.monthShort(month, spansYears && month.month === 1),
        ),
        bars,
        lines,
        money: (value) => this.fmt.money(value),
        compact: (value) => this.fmt.compact(value),
      },
      this.chartTheme.colors(),
    );
  }
}
