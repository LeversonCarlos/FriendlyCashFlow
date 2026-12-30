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
import { MatChipsModule } from '@angular/material/chips';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { EntriesApi } from '../../core/api/ledger.api';
import { Entry, EntryFacets, EntryFilter, MonthFlow, NO_CATEGORY } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { addDays, monthOf } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import {
  BEGINNING,
  DateRange,
  rangeFromParams,
  rangeParams,
  singleMonth,
} from '../../core/format/ranges';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { FlowFigures } from '../../shared/flow-figures';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { PeriodPicker } from '../../shared/period-picker';
import { ACCOUNT_ICON } from '../../shared/account-types';
import { AccountFilter } from '../../shared/pickers/ledger-pickers';
import { saveFile } from '../../shared/save-file';
import { EntryEditor, EntryKind } from './entry-editor';
import { EntryRows } from './entry-rows';
import { SEARCH_PATH, searchParams } from './search-link';

/** How many lines go on screen at a time: a statement of years is read a stretch at a time. */
const STRETCH = 300;

/**
 * The statement of a period, a month unless another is chosen: what came in and went out, day
 * by day, with the balance each day ended on. The switch of a line says whether it was paid. The headings of description,
 * category and account filter the lines the way a spreadsheet does. Finding entries across
 * months and changing many at once is the job of the search screen.
 */
@Component({
  selector: 'fcf-entries-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    AccountFilter,
    EntryRows,
    FlowFigures,
    Icon,
    LoadState,
    MatChipsModule,
    PeriodPicker,
  ],
  templateUrl: './entries-page.html',
  styleUrl: './entries-page.scss',
})
export class EntriesPage {
  private readonly api = inject(EntriesApi);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);
  private readonly editor = inject(EntryEditor);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly icons = ACCOUNT_ICON;

  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly range = signal<DateRange>(rangeFromParams(this.params));
  /** Set while the statement is of exactly one month: the words of the screen say "month" then. */
  protected readonly oneMonth = computed(() => singleMonth(this.range()) !== null);
  /** How much of its date each day of the list has to say. */
  protected readonly days = computed(() => {
    const { from, to } = this.range();
    if (this.oneMonth()) return 'day';
    return monthOf(from).year === monthOf(to).year ? 'month' : 'year';
  });
  protected readonly accountIds = signal<number[]>(this.numbers('accounts'));
  protected readonly search = SEARCH_PATH;
  /**
   * What these accounts were left owing or owed before the statement: it weighs on every balance
   * of it, so the foot says how much and leads to the entries themselves.
   */
  protected readonly openBefore = computed(() =>
    searchParams({
      status: 'pending',
      accountIds: this.accountIds(),
      from: BEGINNING,
      to: addDays(this.range().from, -1),
    }),
  );
  /** The one account the statement is of, when it is of one. */
  protected readonly onlyAccount = computed(() =>
    this.accountIds().length === 1 ? this.catalog.account(this.accountIds()[0]) : undefined,
  );
  // Category and description leave lines out of what the month has; they do not change the month.
  protected readonly categoryIds = signal<number[]>(this.numbers('categories', true));
  protected readonly texts = signal<string[]>([]);
  protected readonly flow = new Loadable<MonthFlow>();
  /**
   * How the lines of the month on screen are spread over accounts, categories and descriptions.
   * The filters offer what the month has, whatever is active today: in a month of years ago the
   * accounts in use were others.
   */
  protected readonly facets = signal<EntryFacets | null>(null);
  private facetsAsked = 0;

  protected readonly entries = computed(() => this.flow.value()?.entries ?? []);
  protected readonly narrowed = computed(
    () => this.categoryIds().length > 0 || this.texts().length > 0,
  );
  /** The lines the filters of the columns keep. */
  protected readonly shown = computed(() => {
    if (!this.narrowed()) return this.entries();
    const texts = new Set(this.texts());
    const categories = new Set(this.categoryIds());
    return this.entries().filter(
      (entry) =>
        (texts.size === 0 || texts.has(entry.text)) &&
        (categories.size === 0 || this.inCategories(entry, categories)),
    );
  });
  /** How many lines are on screen; the rest comes a stretch at a time. */
  private readonly limit = signal(STRETCH);
  /** The lines on screen: whole days, so that the balance of the last one is the one it ended on. */
  protected readonly listed = computed(() => {
    const shown = this.shown();
    let end = this.limit();
    if (end >= shown.length) return shown;
    while (end < shown.length && shown[end].date === shown[end - 1].date) end++;
    return shown.slice(0, end);
  });
  protected readonly shownSum = computed(() =>
    roundCents(this.shown().reduce((sum, entry) => sum + entry.signedValue, 0)),
  );
  /**
   * With lines left out, the balance of a day is still the one the account ended it with: the
   * balance after the last line of that day, listed or not.
   */
  protected readonly dayBalances = computed(() => {
    if (!this.narrowed()) return null;
    const balances = new Map<string, number>();
    for (const entry of this.entries()) {
      if (entry.balance !== null && entry.balance !== undefined) {
        balances.set(entry.date, entry.balance);
      }
    }
    return balances;
  });
  protected readonly openCount = computed(() => this.shown().filter((entry) => !entry.paid).length);

  constructor() {
    // Kept in the memory of this window alone: another tab has its own account and period.
    this.editor.startFrom(() => ({ accountId: this.onlyAccount()?.id, range: this.range() }));
    effect(() => {
      this.catalog.ledgerRevision();
      const { from, to } = this.range();
      const accountIds = this.accountIds();
      untracked(() => {
        this.limit.set(STRETCH);
        void this.flow.load(() => this.api.period(from, to, accountIds));
      });
    });

    // Each list is counted with the other filters on and without its own, as in a spreadsheet.
    effect(() => {
      this.catalog.ledgerRevision();
      const filter = this.filter();
      untracked(() => void this.countFacets(filter));
    });

    // Period, accounts and categories stay in the address, so a reload or a shared link lands in
    // the same place.
    effect(() => {
      void this.router.navigate([], {
        replaceUrl: true,
        queryParams: {
          ...rangeParams(this.range()),
          accounts: this.accountIds().join(',') || null,
          categories: this.categoryIds().join(',') || null,
        },
      });
    });
  }

  /** What is on screen, in the terms of the search: the period and the filters of the columns. */
  private readonly filter = computed<EntryFilter>(() => ({
    from: this.range().from,
    to: this.range().to,
    accountIds: this.accountIds(),
    categoryIds: this.categoryIds(),
    texts: this.texts(),
  }));

  private numbers(name: string, zeroCounts = false): number[] {
    return (this.params.get(name) ?? '')
      .split(',')
      .filter((part) => part !== '')
      .map(Number)
      .filter((id) => Number.isInteger(id) && (id > 0 || (zeroCounts && id === NO_CATEGORY)));
  }

  /** A category answers for its subcategories; "no category" is a thing to tick like the others. */
  private inCategories(entry: Entry, wanted: ReadonlySet<number>): boolean {
    if (!entry.categoryId) return wanted.has(NO_CATEGORY) && !entry.transferId;
    for (let id: number | null | undefined = entry.categoryId; id;) {
      if (wanted.has(id)) return true;
      id = this.catalog.category(id)?.parentId;
    }
    return false;
  }

  /** Without the counts the filters still work: they list every account and category. */
  private async countFacets(filter: EntryFilter): Promise<void> {
    const asked = ++this.facetsAsked;
    const facets = await this.api.facets(filter).catch(() => null);
    if (asked === this.facetsAsked) this.facets.set(facets);
  }

  protected clearColumnFilters(): void {
    this.categoryIds.set([]);
    this.texts.set([]);
  }

  protected reload(): void {
    this.range.update((range) => ({ ...range }));
  }

  protected showMore(): void {
    this.limit.update((limit) => limit + STRETCH);
  }

  protected record(kind: EntryKind): void {
    void this.editor.create(kind);
  }

  protected showAllAccounts(): void {
    this.accountIds.set([]);
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  /** The switch of a line settles it; switched back, it takes the payment back. */
  protected settle(entry: Entry): void {
    void this.editor.settle(entry);
  }

  protected async exportCsv(): Promise<void> {
    try {
      const file = await this.api.export(this.filter());
      const { from, to } = this.range();
      saveFile(file, `friendly-cash-flow-${from}_${to}.csv`);
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
