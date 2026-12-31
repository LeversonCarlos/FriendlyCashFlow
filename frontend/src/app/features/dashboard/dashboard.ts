import { NgTemplateOutlet } from '@angular/common';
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
import { currentMonth, monthKey, today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Viewport } from '../../core/viewport';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';
import { EntryStateMark } from '../../shared/entry-state';
import { FlowFigures } from '../../shared/flow-figures';
import { Icon } from '../../shared/icon';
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

/** The purchases of one card that fall due on the same day. */
interface Invoice {
  accountId: number;
  card: string;
  dueDate: IsoDate;
  count: number;
  total: number;
}

/** What is open, as it is paid: an entry, or the invoice of a card. */
interface OpenItem {
  key: string;
  date: IsoDate;
  entry?: Entry;
  invoice?: Invoice;
}

/**
 * A line of what is open. The first one of each day carries the day, and the last one the balance
 * of the accounts once all that falls due until then is settled; what is late has none.
 */
interface OpenLine extends OpenItem {
  day: { number: string; beside: string; today: boolean; balance: number | null } | null;
  closing: number | null;
}

/** How many lines of each part of what is open a phone lists. */
const PHONE_LINES = 5;

/**
 * Today on one screen, without scrolling the page: what came in and went out this month, what is
 * late or falls due in the next thirty days (a click opens it to be settled) with the balance each
 * day ends on, and where the money is, account by account.
 */

@Component({
  selector: 'fcf-dashboard',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    NgTemplateOutlet,
    RouterLink,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    EntryStateMark,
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
   * A phone shows the first lines of each part of what is open, so that the accounts under them
   * are a short scroll away; a wider window has a pane for each.
   */
  protected listed<T>(items: T[]): T[] {
    return this.viewport.phone() ? items.slice(0, PHONE_LINES) : items;
  }

  protected readonly overdueLines = computed(() => this.lines(this.data.value()?.overdue));
  protected readonly upcomingLines = computed(() => this.lines(this.data.value()?.upcoming));

  private lines(entries: Entry[] = []): OpenLine[] {
    const items = this.items(entries);
    const balances = new Map(this.data.value()?.ahead.map((day) => [day.date, day.balance]));
    const now = today();
    return items.map((item, index) => {
      const { date } = item;
      const balance = balances.get(date) ?? null;
      return {
        ...item,
        day:
          items[index - 1]?.date === date
            ? null
            : { number: date.slice(8), beside: this.beside(date), today: date === now, balance },
        closing: items[index + 1]?.date === date ? null : balance,
      };
    });
  }

  /** Something late may be of any year; what is to come is always within thirty days. */
  private beside(date: IsoDate): string {
    const now = today();
    if (date.slice(0, 7) === now.slice(0, 7)) return this.fmt.besideDay(date, 'day');
    const late = date < now && date.slice(0, 4) !== now.slice(0, 4);
    return this.fmt.besideDay(date, late ? 'year' : 'month');
  }

  /**
   * The purchases of a card that fall due on the same day are one payment, the invoice, so they
   * are one line with their sum; the rest is a line each.
   */
  private items(entries: Entry[]): OpenItem[] {
    const cards = new Map(
      this.catalog
        .accounts()
        .filter((account) => account.type === 'creditCard')
        .map((account) => [account.id, account.text]),
    );
    const items: OpenItem[] = [];
    const invoices = new Map<string, Invoice>();
    for (const entry of entries) {
      const card = entry.accountId != null ? cards.get(entry.accountId) : undefined;
      if (card === undefined || entry.transferId) {
        items.push({ key: `e${entry.id}`, date: entry.dueDate, entry });
        continue;
      }
      const key = `i${entry.accountId}:${entry.dueDate}`;
      let invoice = invoices.get(key);
      if (!invoice) {
        invoice = { accountId: entry.accountId!, card, dueDate: entry.dueDate, count: 0, total: 0 };
        invoices.set(key, invoice);
        items.push({ key, date: entry.dueDate, invoice });
      }
      invoice.count += 1;
      invoice.total = roundCents(invoice.total + entry.signedValue);
    }
    return items;
  }

  protected readonly overdueTotal = computed(() => this.sum(this.data.value()?.overdue));
  protected readonly upcomingTotal = computed(() => this.sum(this.data.value()?.upcoming));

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
