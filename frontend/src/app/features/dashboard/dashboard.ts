import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { AccountType, Dashboard, DashboardAccount, Entry } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { currentMonth, monthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';
import { Chart } from '../../shared/charts/chart';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { balanceAhead } from '../../shared/charts/options';
import { Icon } from '../../shared/icon';
import { StateSwitch } from '../../shared/state-switch';
import { LoadState } from '../../shared/load-state';
import { EntryEditor, EntryKind } from '../entries/entry-editor';

interface AccountGroup {
  type: AccountType;
  balance: number;
  forecast: number;
  accounts: DashboardAccount[];
}

/**
 * Today on one screen, without scrolling the page: what came in and went out this month,
 * what is late or falls due in the next thirty days (settled with one click), where the
 * money is, account by account, and how the balance walks from here if all of it is paid.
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
    StateSwitch,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardPage {
  private readonly api = inject(InsightsApi);
  private readonly router = inject(Router);
  private readonly editor = inject(EntryEditor);
  private readonly translator = inject(Translator);
  private readonly chartTheme = inject(ChartTheme);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  protected readonly month = currentMonth();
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

  /** The day the balance is at its lowest in the next thirty: the one to be ready for. */
  protected readonly lowest = computed(() => {
    const days = this.data.value()?.ahead ?? [];
    return days.reduce<(typeof days)[number] | null>(
      (lowest, day) => (!lowest || day.balance < lowest.balance ? day : lowest),
      null,
    );
  });

  protected readonly aheadChart = computed(() => {
    const days = this.data.value()?.ahead ?? [];
    return balanceAhead(
      {
        // Day and month are enough on an axis of thirty days.
        days: days.map((day) => this.fmt.date(day.date).slice(0, 5)),
        balances: days.map((day) => day.balance),
        name: this.translator.text('home.aheadBalance'),
        lowestName: this.translator.text('home.lowest'),
        money: (value) => this.fmt.money(value),
        compact: (value) => this.fmt.compact(value),
      },
      this.chartTheme.colors(),
    );
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      untracked(() => this.reload());
    });
  }

  protected reload(): void {
    void this.data.load(() => this.api.dashboard());
  }

  protected record(kind: EntryKind): void {
    void this.editor.create(kind);
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  /** A settled line leaves this list, which is of what is still open. */
  protected settle(entry: Entry): void {
    void this.editor.settle(entry);
  }

  /** A card opens on its invoice, which is how it is looked at; any other account, on its statement. */
  protected statementOf(account: DashboardAccount): void {
    const m = monthKey(this.month);
    if (account.type === 'creditCard') {
      void this.router.navigate(['/cards'], { queryParams: { card: account.id, m } });
    } else {
      void this.router.navigate(['/entries'], { queryParams: { m, accounts: account.id } });
    }
  }

  private sum(entries: Entry[] | undefined): number {
    return roundCents((entries ?? []).reduce((total, entry) => total + entry.signedValue, 0));
  }
}
