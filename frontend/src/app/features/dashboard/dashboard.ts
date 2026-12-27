import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { EntriesApi } from '../../core/api/ledger.api';
import { CategoryShare, Dashboard, Entry, InsightSeverity } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { YearMonth, currentMonth, firstDay, lastDay, monthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Translator } from '../../core/translator';
import { Chart, ChartPoint } from '../../shared/charts/chart';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { cartesian } from '../../shared/charts/options';
import { Icon, IconName } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MonthSwitcher } from '../../shared/month-switcher';
import { EntryEditor } from '../entries/entry-editor';

const SEVERITY_ICON: Record<InsightSeverity, IconName> = {
  positive: 'sparkles',
  info: 'info',
  warning: 'alert',
  critical: 'critical',
};

/** The month at a glance: where the money stands, where it is going and what asks for attention. */
@Component({
  selector: 'fcf-dashboard',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    Chart,
    Icon,
    LoadState,
    MonthSwitcher,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardPage {
  private readonly api = inject(InsightsApi);
  private readonly entries = inject(EntriesApi);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);
  private readonly editor = inject(EntryEditor);
  private readonly translator = inject(Translator);
  private readonly chartTheme = inject(ChartTheme);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  protected readonly month = signal<YearMonth>(currentMonth());
  protected readonly data = new Loadable<Dashboard>();
  protected readonly severityIcon = SEVERITY_ICON;

  protected readonly firstName = computed(() => this.session.user()?.name.split(' ')[0] ?? '');
  protected readonly monthKey = computed(() => monthKey(this.month()));

  /** A workspace that has never had an entry gets an invitation, not a wall of zeros. */
  protected readonly brandNew = computed(() => {
    const data = this.data.value();
    return (
      !!data &&
      data.cashflow.every((month) => month.income === 0 && month.expense === 0) &&
      data.accounts.every((account) => account.balance === 0 && account.pending === 0) &&
      data.bills.items.length === 0
    );
  });

  /** What is still open from earlier months: the part of the projection the month's own figures do not explain. */
  protected readonly carriedPending = computed(() => {
    const kpis = this.data.value()?.kpis;
    if (!kpis) return 0;
    return roundCents(
      kpis.projectedBalance - kpis.balance - kpis.pendingIncome + kpis.pendingExpense,
    );
  });

  protected readonly incomeChange = computed(() => {
    const kpis = this.data.value()?.kpis;
    return kpis && kpis.previousIncome > 0 ? kpis.income / kpis.previousIncome - 1 : null;
  });
  protected readonly expenseVersusAverage = computed(() => {
    const kpis = this.data.value()?.kpis;
    return kpis && kpis.averageExpense > 0 ? kpis.expense / kpis.averageExpense - 1 : null;
  });
  protected readonly largestShare = computed(() =>
    Math.max(0.0001, ...(this.data.value()?.topExpenses ?? []).map((item) => item.share)),
  );
  protected readonly accountsTotal = computed(() =>
    (this.data.value()?.accounts ?? []).reduce((sum, account) => sum + account.balance, 0),
  );

  protected readonly cashflowChart = computed(() => {
    const months = this.data.value()?.cashflow ?? [];
    return cartesian(
      {
        categories: months.map((month) => this.fmt.monthShort(month, month.month === 1)),
        bars: [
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
        ],
        money: (value) => this.fmt.money(value),
        compact: (value) => this.fmt.compact(value),
      },
      this.chartTheme.colors(),
    );
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const month = this.month();
      untracked(() => void this.data.load(() => this.api.dashboard(month)));
    });
  }

  protected reload(): void {
    void this.data.load(() => this.api.dashboard(this.month()));
  }

  protected newEntry(): void {
    void this.editor.create();
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  protected async pay(entry: Entry): Promise<void> {
    try {
      await this.entries.pay(entry.id);
      this.catalog.ledgerChanged();
      this.notifier.done(entry.type === 'income' ? 'entries.markedReceived' : 'entries.markedPaid');
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  /** Opens the entries behind a figure: the expenses of a category in the month on screen. */
  protected drill(item: CategoryShare): void {
    void this.router.navigate(['/entries'], {
      queryParams: {
        view: 'search',
        type: 'expense',
        from: firstDay(this.month()),
        to: lastDay(this.month()),
        ...(item.categoryId ? { category: item.categoryId } : { uncategorized: true }),
      },
    });
  }

  protected openMonth(point: ChartPoint): void {
    const month = this.data.value()?.cashflow[point.dataIndex];
    if (month) void this.router.navigate(['/entries'], { queryParams: { m: monthKey(month) } });
  }
}
