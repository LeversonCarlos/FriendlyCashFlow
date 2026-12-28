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
import { AccountType, Dashboard, DashboardAccount, Entry } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { YearMonth, currentMonth, monthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Translator } from '../../core/translator';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';
import { Chart, ChartPoint } from '../../shared/charts/chart';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { cartesian } from '../../shared/charts/options';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MonthPicker } from '../../shared/month-picker';
import { EntryEditor, EntryKind } from '../entries/entry-editor';

interface AccountGroup {
  type: AccountType;
  balance: number;
  forecast: number;
  accounts: DashboardAccount[];
}

/**
 * The month on one screen, without scrolling the page: what came in and went out, what is
 * late or about to fall due (settled with one click), and where the money is, account by
 * account, now and at the end of the month.
 */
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
    MonthPicker,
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
  protected readonly icons = ACCOUNT_ICON;

  /** A workspace that has never had an entry gets an invitation, not a wall of zeros. */
  protected readonly brandNew = computed(() => {
    const data = this.data.value();
    return (
      !!data &&
      data.history.every((month) => month.income === 0 && month.expense === 0) &&
      data.accounts.every((account) => account.balance === 0 && account.forecast === 0) &&
      data.overdue.length + data.upcoming.length === 0
    );
  });

  protected readonly result = computed(() => {
    const figures = this.data.value()?.figures;
    return figures ? roundCents(figures.income - figures.expense) : 0;
  });

  protected readonly groups = computed<AccountGroup[]>(() => {
    const accounts = this.data.value()?.accounts ?? [];
    return ACCOUNT_TYPES.map((type) => {
      const ofType = accounts.filter((account) => account.type === type);
      return {
        type,
        accounts: ofType,
        balance: roundCents(ofType.reduce((sum, account) => sum + account.balance, 0)),
        forecast: roundCents(ofType.reduce((sum, account) => sum + account.forecast, 0)),
      };
    }).filter((group) => group.accounts.length > 0);
  });

  protected readonly overdueTotal = computed(() => this.sum(this.data.value()?.overdue));
  protected readonly upcomingTotal = computed(() => this.sum(this.data.value()?.upcoming));

  protected readonly historyChart = computed(() => {
    const months = this.data.value()?.history ?? [];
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

  protected record(kind: EntryKind): void {
    void this.editor.create(kind);
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  protected async settle(entry: Entry): Promise<void> {
    try {
      await this.entries.pay(entry.id);
      this.catalog.ledgerChanged();
      this.notifier.done(entry.type === 'income' ? 'entries.markedReceived' : 'entries.markedPaid');
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  /** A card opens on its invoice, which is how it is looked at; any other account, on its statement. */
  protected statementOf(account: DashboardAccount): void {
    const m = monthKey(this.month());
    if (account.type === 'creditCard') {
      void this.router.navigate(['/cards'], { queryParams: { card: account.id, m } });
    } else {
      void this.router.navigate(['/entries'], { queryParams: { m, accounts: account.id } });
    }
  }

  protected openMonth(point: ChartPoint): void {
    const month = this.data.value()?.history[point.dataIndex];
    if (month) void this.router.navigate(['/entries'], { queryParams: { m: monthKey(month) } });
  }

  private sum(entries: Entry[] | undefined): number {
    return roundCents((entries ?? []).reduce((total, entry) => total + entry.signedValue, 0));
  }
}
