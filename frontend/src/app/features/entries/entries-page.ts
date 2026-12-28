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
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { EntriesApi } from '../../core/api/ledger.api';
import { Entry, EntryFacets, EntryFilter, MonthFlow, NO_CATEGORY } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import {
  YearMonth,
  currentMonth,
  firstDay,
  lastDay,
  monthKey,
  parseMonthKey,
} from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MonthPicker } from '../../shared/month-picker';
import { AccountFilter } from '../../shared/pickers/ledger-pickers';
import { saveFile } from '../../shared/save-file';
import { EntryEditor, EntryKind } from './entry-editor';
import { EntryRows } from './entry-rows';

/**
 * The statement of a month: what came in and went out, day by day, with the balance each day
 * ended on. The switch of a line says whether it was paid. The headings of description,
 * category and account filter the lines the way a spreadsheet does. Finding entries across
 * months and changing many at once is the job of the search screen.
 */
@Component({
  selector: 'fcf-entries-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    AccountFilter,
    EntryRows,
    Icon,
    LoadState,
    MonthPicker,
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

  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly month = signal<YearMonth>(
    parseMonthKey(this.params.get('m')) ?? currentMonth(),
  );
  protected readonly accountIds = signal<number[]>(this.numbers('accounts'));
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
  protected readonly result = computed(() => {
    const statement = this.flow.value();
    return statement ? roundCents(statement.income - statement.expense) : 0;
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const month = this.month();
      const accountIds = this.accountIds();
      untracked(() => void this.flow.load(() => this.api.month(month, accountIds)));
    });

    // Each list is counted with the other filters on and without its own, as in a spreadsheet.
    effect(() => {
      this.catalog.ledgerRevision();
      const filter = this.filter();
      untracked(() => void this.countFacets(filter));
    });

    // Month, accounts and categories stay in the address, so a reload or a shared link lands in
    // the same place.
    effect(() => {
      void this.router.navigate([], {
        replaceUrl: true,
        queryParams: {
          m: monthKey(this.month()),
          accounts: this.accountIds().join(',') || null,
          categories: this.categoryIds().join(',') || null,
        },
      });
    });
  }

  /** What is on screen, in the terms of the search: the month and the filters of the columns. */
  private readonly filter = computed<EntryFilter>(() => ({
    from: firstDay(this.month()),
    to: lastDay(this.month()),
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
    this.month.update((month) => ({ ...month }));
  }

  protected record(kind: EntryKind): void {
    const [only] = this.accountIds().length === 1 ? this.accountIds() : [null];
    void this.editor.create(kind, { accountId: only });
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
      saveFile(file, `friendly-cash-flow-${monthKey(this.month())}.csv`);
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
