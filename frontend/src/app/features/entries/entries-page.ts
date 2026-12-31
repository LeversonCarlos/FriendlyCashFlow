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
import {
  Entry,
  EntryFacets,
  EntryFilter,
  EntryState,
  MonthFlow,
  NO_CATEGORY,
} from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { addDays, monthOf } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { BEGINNING, DateRange, singleMonth } from '../../core/format/ranges';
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
import { readStatement, statementParams } from './statement-link';

const STRETCH = 300;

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

  private readonly asked = readStatement(inject(ActivatedRoute).snapshot.queryParamMap);

  protected readonly range = signal<DateRange>(this.asked.range);
  protected readonly oneMonth = computed(() => singleMonth(this.range()) !== null);
  protected readonly days = computed(() => {
    const { from, to } = this.range();
    if (this.oneMonth()) return 'day';
    return monthOf(from).year === monthOf(to).year ? 'month' : 'year';
  });
  protected readonly accountIds = signal<number[]>([...this.asked.accountIds]);
  protected readonly search = SEARCH_PATH;
  protected readonly openBefore = computed(() =>
    searchParams({
      status: 'pending',
      accountIds: this.accountIds(),
      from: BEGINNING,
      to: addDays(this.range().from, -1),
    }),
  );
  protected readonly onlyAccount = computed(() =>
    this.accountIds().length === 1 ? this.catalog.account(this.accountIds()[0]) : undefined,
  );
  protected readonly categoryIds = signal<number[]>([...this.asked.categoryIds]);
  protected readonly texts = signal<string[]>([]);
  protected readonly status = signal<EntryState>('all');
  protected readonly flow = new Loadable<MonthFlow>();
  protected readonly facets = signal<EntryFacets | null>(null);
  private facetsAsked = 0;

  protected readonly entries = computed(() => this.flow.value()?.entries ?? []);
  protected readonly narrowed = computed(
    () => this.categoryIds().length > 0 || this.texts().length > 0 || this.status() !== 'all',
  );
  protected readonly shown = computed(() => {
    if (!this.narrowed()) return this.entries();
    const texts = new Set(this.texts());
    const categories = new Set(this.categoryIds());
    const status = this.status();
    return this.entries().filter(
      (entry) =>
        (status === 'all' || entry.paid === (status === 'paid')) &&
        (texts.size === 0 || texts.has(entry.text)) &&
        (categories.size === 0 || this.inCategories(entry, categories)),
    );
  });
  private readonly limit = signal(STRETCH);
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

    effect(() => {
      this.catalog.ledgerRevision();
      const filter = this.filter();
      untracked(() => void this.countFacets(filter));
    });

    effect(() => {
      void this.router.navigate([], {
        replaceUrl: true,
        queryParams: statementParams({
          range: this.range(),
          accountIds: this.accountIds(),
          categoryIds: this.categoryIds(),
        }),
      });
    });
  }

  private readonly filter = computed<EntryFilter>(() => ({
    from: this.range().from,
    to: this.range().to,
    accountIds: this.accountIds(),
    categoryIds: this.categoryIds(),
    texts: this.texts(),
    paid: this.status() === 'all' ? undefined : this.status() === 'paid',
  }));

  private inCategories(entry: Entry, wanted: ReadonlySet<number>): boolean {
    if (!entry.categoryId) return wanted.has(NO_CATEGORY) && !entry.transferId;
    for (let id: number | null | undefined = entry.categoryId; id;) {
      if (wanted.has(id)) return true;
      id = this.catalog.category(id)?.parentId;
    }
    return false;
  }

  private async countFacets(filter: EntryFilter): Promise<void> {
    const asked = ++this.facetsAsked;
    const facets = await this.api.facets(filter).catch(() => null);
    if (asked === this.facetsAsked) this.facets.set(facets);
  }

  protected clearColumnFilters(): void {
    this.categoryIds.set([]);
    this.texts.set([]);
    this.status.set('all');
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
