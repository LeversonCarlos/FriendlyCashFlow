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
import { MatDialog } from '@angular/material/dialog';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { EntriesApi } from '../../core/api/ledger.api';
import {
  BulkResult,
  Entry,
  EntryFacets,
  EntryFilter,
  EntrySearchResult,
  EntrySort,
  EntryType,
  NO_CATEGORY,
} from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { DateRange, presetRange, rangeFromParams } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MoneyInput } from '../../shared/money-input';
import { ChoiceFilter, injectChoices } from '../../shared/pickers/choice';
import { AccountFilter, CategoryFilter } from '../../shared/pickers/ledger-pickers';
import { FilterLine } from '../../shared/filter-line';
import { PeriodPicker } from '../../shared/period-picker';
import { saveFile } from '../../shared/save-file';
import { BulkEditDialog } from './bulk-edit-dialog';
import { EntryEditor } from './entry-editor';
import { EntryRows } from './entry-rows';

type Status = 'all' | 'paid' | 'pending';
/** What kind of line to look for; "transfer" is money moved between the person's own accounts. */
type Kind = 'any' | EntryType | 'transfer';

const PAGE_SIZE = 100;
/** What the search looks at until told otherwise: recent enough to answer most questions. */
const USUAL_PERIOD = 'last12';
/** The most entries one bulk change takes, as enforced by the API. */
const BULK_LIMIT = 5000;
const TYPING_PAUSE = 300;
const NO_SELECTION: ReadonlySet<number> = new Set();

/**
 * Finds entries across every month and changes them together. Each filter narrows the list as
 * soon as it is set; ticking lines turns the bar at the bottom into what can be done with them.
 */
@Component({
  selector: 'fcf-search-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatMenuModule,
    MatTooltipModule,
    TranslocoDirective,
    AccountFilter,
    CategoryFilter,
    ChoiceFilter,
    EntryRows,
    Icon,
    LoadState,
    MoneyInput,
    FilterLine,
    PeriodPicker,
  ],
  templateUrl: './search-page.html',
  styleUrl: './entries-page.scss',
  host: { '(document:keydown.escape)': 'clearSelection()' },
})
export class SearchPage {
  private readonly api = inject(EntriesApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly editor = inject(EntryEditor);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  // Other screens send people here with a filter already set: "what is in this category?".
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly typed = signal(this.params.get('text') ?? '');
  private readonly text = signal(this.typed());
  protected readonly kind = signal<Kind>((this.params.get('type') as EntryType) ?? 'any');
  protected readonly status = signal<Status>((this.params.get('status') as Status) ?? 'all');
  protected readonly accountIds = signal<number[]>(this.numbers('account'));
  // "Without a category" is one more thing to tick among the categories.
  protected readonly categoryIds = signal<number[]>(
    this.params.get('uncategorized') === 'true' ? [NO_CATEGORY] : this.numbers('category'),
  );
  /** Income or expense when the search is about one of them; it narrows the categories offered. */
  protected readonly type = computed<EntryType | null>(() => {
    const kind = this.kind();
    return kind === 'expense' || kind === 'income' ? kind : null;
  });
  protected readonly range = signal<DateRange>(rangeFromParams(this.params, USUAL_PERIOD));
  /** Whole descriptions ticked in the list of the column, besides the words typed. */
  protected readonly texts = signal<string[]>([]);
  protected readonly minValue = signal<number | null>(null);
  protected readonly maxValue = signal<number | null>(null);
  protected readonly sort = signal<EntrySort>('-date');
  /** Some filter besides the words is on: the button that holds them on a phone says so. */
  protected readonly narrowed = computed(
    () =>
      this.kind() !== 'any' ||
      this.status() !== 'all' ||
      this.accountIds().length > 0 ||
      this.categoryIds().length > 0 ||
      this.minValue() !== null ||
      this.maxValue() !== null,
  );

  private readonly filter = computed<EntryFilter>(() => {
    const status = this.status();
    const range = this.range();
    return {
      text: this.text().trim() || undefined,
      type: this.type() ?? undefined,
      paid: status === 'all' ? undefined : status === 'paid',
      texts: this.texts(),
      accountIds: this.accountIds(),
      categoryIds: this.categoryIds(),
      from: range.preset === 'everything' ? undefined : range.from,
      to: range.preset === 'everything' ? undefined : range.to,
      minValue: this.minValue() ?? undefined,
      maxValue: this.maxValue() ?? undefined,
      transfers: this.kind() === 'transfer' || undefined,
    };
  });

  private readonly choices = injectChoices();
  protected readonly kinds = computed(() =>
    this.choices<Kind>([
      ['any', 'search.anyKind'],
      ['expense', 'search.onlyExpenses'],
      ['income', 'search.onlyIncome'],
      ['transfer', 'entries.onlyTransfers'],
    ]),
  );
  protected readonly statuses = computed(() =>
    this.choices<Status>([
      ['all', 'search.anyStatus'],
      ['paid', 'entries.statusPaid'],
      ['pending', 'entries.statusPending'],
    ]),
  );
  protected readonly sorts = computed(() =>
    this.choices<EntrySort>([
      ['-date', 'entries.sortNewest'],
      ['date', 'entries.sortOldest'],
      ['-value', 'entries.sortHighest'],
      ['value', 'entries.sortLowest'],
      ['text', 'entries.sortText'],
    ]),
  );

  /** How the matches are spread over accounts and categories, for the filters of the columns. */
  protected readonly facets = signal<EntryFacets | null>(null);
  private facetsAsked = 0;
  protected readonly filtered = computed(
    () =>
      this.range().preset !== USUAL_PERIOD ||
      Object.entries(this.filter()).some(
        ([name, value]) =>
          name !== 'from' &&
          name !== 'to' &&
          (Array.isArray(value) ? value.length > 0 : value !== undefined),
      ),
  );

  protected readonly search = new Loadable<EntrySearchResult>();
  protected readonly found = signal<Entry[]>([]);
  protected readonly loadingMore = signal(false);

  protected readonly selection = signal<ReadonlySet<number>>(NO_SELECTION);
  protected readonly working = signal(false);

  private readonly selected = computed(() =>
    this.found().filter((entry) => this.selection().has(entry.id)),
  );
  /** Ticked entries may be on pages not loaded, after "select all results". */
  protected readonly selectedCount = computed(() => this.selection().size);
  protected readonly selectedSum = computed(() =>
    this.selected().length === this.selectedCount()
      ? roundCents(this.selected().reduce((sum, entry) => sum + entry.signedValue, 0))
      : null,
  );
  protected readonly total = computed(() => this.search.value()?.total ?? 0);
  protected readonly hasMore = computed(() => this.found().length < this.total());
  protected readonly canSelectEverything = computed(
    () =>
      this.found().length > 0 &&
      this.found().every((entry) => this.selection().has(entry.id)) &&
      this.total() > this.found().length &&
      this.total() <= BULK_LIMIT,
  );

  private typingTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const filter = this.filter();
      const sort = this.sort();
      untracked(() => {
        this.clearSelection();
        void this.search
          .load(() => this.api.search(filter, 1, PAGE_SIZE, sort))
          .then(() => this.found.set(this.search.value()?.items ?? []));
      });
    });
    // The counts depend on the filters but not on the order of the list.
    effect(() => {
      this.catalog.ledgerRevision();
      const filter = this.filter();
      untracked(() => void this.countFacets(filter));
    });
  }

  /** Without the counts the filters still work: they list every account and category. */
  private async countFacets(filter: EntryFilter): Promise<void> {
    const asked = ++this.facetsAsked;
    const facets = await this.api.facets(filter).catch(() => null);
    if (asked === this.facetsAsked) this.facets.set(facets);
  }

  /** The list follows what is typed, after a pause: no button to press. */
  protected type_(text: string): void {
    this.typed.set(text);
    clearTimeout(this.typingTimer);
    this.typingTimer = setTimeout(() => this.text.set(text), TYPING_PAUSE);
  }

  protected clearFilters(): void {
    clearTimeout(this.typingTimer);
    this.typed.set('');
    this.text.set('');
    this.kind.set('any');
    this.status.set('all');
    this.texts.set([]);
    this.accountIds.set([]);
    this.categoryIds.set([]);
    this.range.set(presetRange(USUAL_PERIOD));
    this.minValue.set(null);
    this.maxValue.set(null);
  }

  protected reload(): void {
    this.catalog.ledgerChanged();
  }

  protected async loadMore(): Promise<void> {
    this.loadingMore.set(true);
    try {
      const page = Math.floor(this.found().length / PAGE_SIZE) + 1;
      const next = await this.api.search(this.filter(), page, PAGE_SIZE, this.sort());
      this.found.update((current) => [...current, ...next.items]);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.loadingMore.set(false);
    }
  }

  /** Ticks every entry the search matches, including the ones on pages not loaded yet. */
  protected async selectEverything(): Promise<void> {
    this.working.set(true);
    try {
      const ids = new Set<number>();
      for (let page = 1; ids.size < this.total(); page++) {
        const result = await this.api.search(this.filter(), page, 500, this.sort());
        if (result.items.length === 0) break;
        result.items.forEach((entry) => ids.add(entry.id));
      }
      this.selection.set(ids);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.working.set(false);
    }
  }

  protected clearSelection(): void {
    if (this.selection().size > 0) this.selection.set(NO_SELECTION);
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  protected setPaid(paid: boolean): Promise<void> {
    return this.inBulk(() => this.api.bulkUpdate([...this.selection()], { paid }));
  }

  protected async editSelected(): Promise<void> {
    const result = await firstValueFrom(
      this.dialog
        .open<BulkEditDialog, { ids: number[]; sample: Entry[] }, BulkResult>(BulkEditDialog, {
          data: { ids: [...this.selection()], sample: this.selected() },
          width: '620px',
        })
        .afterClosed(),
    );
    if (result) this.afterBulk(result);
  }

  protected async deleteSelected(): Promise<void> {
    if (!(await this.confirm.ask('entries.confirmBulkDelete', { count: this.selectedCount() })))
      return;
    await this.inBulk(() => this.api.bulkDelete([...this.selection()]), 'entries.bulkDeleted');
  }

  protected async exportCsv(): Promise<void> {
    try {
      saveFile(await this.api.export(this.filter()), 'friendly-cash-flow.csv');
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  private async inBulk(
    change: () => Promise<BulkResult>,
    doneKey = 'entries.bulkDone',
  ): Promise<void> {
    this.working.set(true);
    try {
      this.afterBulk(await change(), doneKey);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.working.set(false);
    }
  }

  private afterBulk(result: BulkResult, doneKey = 'entries.bulkDone'): void {
    this.clearSelection();
    this.catalog.ledgerChanged();
    this.notifier.done(result.skipped > 0 ? 'entries.bulkDoneWithSkipped' : doneKey, {
      count: result.affected,
      skipped: result.skipped,
      reason: result.warnings[0] ?? '',
    });
  }

  private numbers(name: string): number[] {
    return this.params.getAll(name).map(Number).filter(Boolean);
  }
}
