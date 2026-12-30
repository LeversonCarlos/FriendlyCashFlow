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
import { AccountType, Dashboard, DashboardAccount, Entry, IsoDate } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { currentMonth, monthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Viewport } from '../../core/viewport';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';
import { Chart } from '../../shared/charts/chart';
import { ChartTheme } from '../../shared/charts/chart-theme';
import { balanceAhead } from '../../shared/charts/options';
import { FlowFigures } from '../../shared/flow-figures';
import { Icon, IconName } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { EntryEditor, EntryKind } from '../entries/entry-editor';
import { monthRange } from '../../core/format/ranges';
import { SEARCH_PATH, searchParams } from '../entries/search-link';
import { STATEMENT_PATH, statementParams } from '../entries/statement-link';

interface AccountGroup {
  type: AccountType;
  balance: number;
  forecast: number;
  accounts: DashboardAccount[];
}

/**
 * Today on one screen, without scrolling the page: what came in and went out this month,
 * what is late or falls due in the next thirty days (a click opens it to be settled), where the
 * money is, account by account, and how the balance walks from here if all of it is paid.
 */
/** The purchases of one card that fall due on the same day. */
interface Invoice {
  accountId: number;
  card: string;
  dueDate: IsoDate;
  count: number;
  total: number;
}

/** A line of what is open: an entry, or the invoice of a card. */
interface OpenLine {
  key: string;
  entry?: Entry;
  invoice?: Invoice;
}

/** How many lines of each part of what is open a phone lists. */
const PHONE_LINES = 5;

@Component({
  selector: 'fcf-dashboard',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    Chart,
    FlowFigures,
    Icon,
    LoadState,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardPage {
  private readonly api = inject(InsightsApi);
  protected readonly viewport = inject(Viewport);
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
  protected readonly search = SEARCH_PATH;
  /** Everything still to pay or receive, whenever it falls due. */
  protected readonly pendingEver = searchParams({ status: 'pending', period: 'everything' });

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

  /** The last line of the accounts: the sum of the lines above it, column by column. */
  protected readonly total = computed(() => {
    const groups = this.groups();
    return {
      balance: roundCents(groups.reduce((sum, group) => sum + group.balance, 0)),
      forecast: roundCents(groups.reduce((sum, group) => sum + group.forecast, 0)),
    };
  });

  /**
   * A phone shows the first lines of each part of what is open, so that the accounts and the
   * chart under them are a short scroll away; a wider window has a pane for each.
   */
  protected listed<T>(items: T[]): T[] {
    return this.viewport.phone() ? items.slice(0, PHONE_LINES) : items;
  }

  protected readonly overdueLines = computed(() => this.lines(this.data.value()?.overdue));
  protected readonly upcomingLines = computed(() => this.lines(this.data.value()?.upcoming));

  /**
   * What is open, as it is paid: the purchases of a card that fall due on the same day are one
   * payment, the invoice, so they are one line with their sum; the rest is a line each.
   */
  private lines(entries: Entry[] = []): OpenLine[] {
    const cards = new Map(
      this.catalog
        .accounts()
        .filter((account) => account.type === 'creditCard')
        .map((account) => [account.id, account.text]),
    );
    const lines: OpenLine[] = [];
    const invoices = new Map<string, Invoice>();
    for (const entry of entries) {
      const card = entry.accountId != null ? cards.get(entry.accountId) : undefined;
      if (card === undefined || entry.transferId) {
        lines.push({ key: `e${entry.id}`, entry });
        continue;
      }
      const key = `i${entry.accountId}:${entry.dueDate}`;
      let invoice = invoices.get(key);
      if (!invoice) {
        invoice = { accountId: entry.accountId!, card, dueDate: entry.dueDate, count: 0, total: 0 };
        invoices.set(key, invoice);
        lines.push({ key, invoice });
      }
      invoice.count += 1;
      invoice.total = roundCents(invoice.total + entry.signedValue);
    }
    return lines;
  }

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

  /** What kind of line it is, where an invoice shows its card. */
  protected kindIcon(entry: Entry): IconName {
    if (entry.transferId) return 'transfer';
    return entry.type === 'income' ? 'arrow-up-right' : 'arrow-down-right';
  }

  /** A card opens on its invoice, which is how it is looked at; any other account, on its statement. */
  protected statementOf(account: DashboardAccount): void {
    const m = monthKey(this.month);
    if (account.type === 'creditCard') {
      void this.router.navigate(['/cards'], { queryParams: { card: account.id, m } });
    } else {
      void this.router.navigate([STATEMENT_PATH], {
        queryParams: statementParams({
          range: monthRange(this.month),
          accountIds: [account.id],
        }),
      });
    }
  }

  private sum(entries: Entry[] | undefined): number {
    return roundCents((entries ?? []).reduce((total, entry) => total + entry.signedValue, 0));
  }
}
