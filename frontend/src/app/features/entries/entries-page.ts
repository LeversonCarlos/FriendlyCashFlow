import { DOCUMENT } from '@angular/common';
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
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { EntriesApi } from '../../core/api/ledger.api';
import {
  BulkResult,
  Entry,
  EntryFilter,
  EntrySearchResult,
  EntrySort,
  EntryType,
  MonthFlow,
} from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { YearMonth, currentMonth, monthKey, parseMonthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MoneyInput } from '../../shared/money-input';
import { MonthSwitcher } from '../../shared/month-switcher';
import { BulkEditDialog } from './bulk-edit-dialog';
import { EntryEditor } from './entry-editor';
import { EntryRows } from './entry-rows';

type View = 'month' | 'search';
type Status = 'all' | 'paid' | 'pending';

const PAGE_SIZE = 100;
/** The most entries one bulk change takes, as enforced by the API. */
const BULK_LIMIT = 5000;
const NO_SELECTION: ReadonlySet<number> = new Set();

/**
 * The ledger. "Month" is the statement of one month with its running balance; "Search" finds
 * entries across every month. In both, ticking lines opens the bar for changing them together.
 */
@Component({
  selector: 'fcf-entries-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoDirective,
    Icon,
    LoadState,
    MoneyInput,
    MonthSwitcher,
    EntryRows,
  ],
  templateUrl: './entries-page.html',
  styleUrl: './entries-page.scss',
  host: { '(document:keydown.escape)': 'clearSelection()' },
})
export class EntriesPage {
  private readonly api = inject(EntriesApi);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly editor = inject(EntryEditor);
  private readonly document = inject(DOCUMENT);
  protected readonly session = inject(Session);
  protected readonly catalog = inject(Catalog);
  protected readonly fmt = inject(Formatter);

  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly view = signal<View>(this.params.get('view') === 'search' ? 'search' : 'month');
  protected readonly month = signal<YearMonth>(
    parseMonthKey(this.params.get('m')) ?? currentMonth(),
  );
  protected readonly accountId = signal<number | null>(Number(this.params.get('account')) || null);
  protected readonly flow = new Loadable<MonthFlow>();

  // What is typed in the search form; it becomes `filter` when the search runs.
  protected readonly text = signal(this.params.get('text') ?? '');
  protected readonly type = signal<EntryType | null>(
    (this.params.get('type') as EntryType) || null,
  );
  protected readonly status = signal<Status>((this.params.get('status') as Status) || 'all');
  protected readonly accountIds = signal<number[]>([]);
  protected readonly categoryIds = signal<number[]>(
    this.params.getAll('category').map(Number).filter(Boolean),
  );
  protected readonly from = signal(this.params.get('from') ?? '');
  protected readonly to = signal(this.params.get('to') ?? '');
  protected readonly minValue = signal<number | null>(null);
  protected readonly maxValue = signal<number | null>(null);
  protected readonly uncategorized = signal(this.params.get('uncategorized') === 'true');
  protected readonly transfersOnly = signal(false);
  protected readonly sort = signal<EntrySort>('-date');
  protected readonly moreFilters = signal(false);

  private readonly filter = signal<EntryFilter>(this.readFilter());
  protected readonly search = new Loadable<EntrySearchResult>();
  protected readonly found = signal<Entry[]>([]);
  protected readonly loadingMore = signal(false);

  protected readonly selection = signal<ReadonlySet<number>>(NO_SELECTION);
  protected readonly working = signal(false);

  protected readonly entries = computed(() =>
    this.view() === 'month' ? (this.flow.value()?.entries ?? []) : this.found(),
  );
  protected readonly selected = computed(() =>
    this.entries().filter((entry) => this.selection().has(entry.id)),
  );
  /** Ticked entries may be on pages not loaded, after "select all results". */
  protected readonly selectedCount = computed(() => this.selection().size);
  protected readonly selectedSum = computed(() =>
    roundCents(this.selected().reduce((sum, entry) => sum + entry.signedValue, 0)),
  );
  protected readonly allTicked = computed(
    () =>
      this.entries().length > 0 && this.entries().every((entry) => this.selection().has(entry.id)),
  );
  protected readonly hasMore = computed(
    () => this.found().length < (this.search.value()?.total ?? 0),
  );
  protected readonly canSelectEverything = computed(() => {
    const total = this.search.value()?.total ?? 0;
    return (
      this.view() === 'search' &&
      this.allTicked() &&
      total > this.found().length &&
      total <= BULK_LIMIT
    );
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const month = this.month();
      const accountId = this.accountId();
      if (this.view() !== 'month') return;
      untracked(() => {
        this.clearSelection();
        void this.flow.load(() => this.api.month(month, accountId));
      });
    });

    effect(() => {
      this.catalog.ledgerRevision();
      const filter = this.filter();
      const sort = this.sort();
      if (this.view() !== 'search') return;
      untracked(() => {
        this.clearSelection();
        void this.search
          .load(() => this.api.search(filter, 1, PAGE_SIZE, sort))
          .then(() => this.found.set(this.search.value()?.items ?? []));
      });
    });

    effect(() => this.rememberInUrl());
  }

  protected runSearch(): void {
    this.filter.set(this.readFilter());
  }

  protected clearFilters(): void {
    this.text.set('');
    this.type.set(null);
    this.status.set('all');
    this.accountIds.set([]);
    this.categoryIds.set([]);
    this.from.set('');
    this.to.set('');
    this.minValue.set(null);
    this.maxValue.set(null);
    this.uncategorized.set(false);
    this.transfersOnly.set(false);
    this.runSearch();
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

  protected toggleAll(): void {
    this.selection.set(
      this.allTicked() ? NO_SELECTION : new Set(this.entries().map((entry) => entry.id)),
    );
  }

  /** Ticks every entry the search matches, including the ones on pages not loaded yet. */
  protected async selectEverything(): Promise<void> {
    this.working.set(true);
    try {
      const ids = new Set<number>();
      const total = this.search.value()?.total ?? 0;
      for (let page = 1; ids.size < total; page++) {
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

  protected newEntry(): void {
    void this.editor.create({
      accountId: this.view() === 'month' ? this.accountId() : null,
    });
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  /** One click on the mark of a line settles it, or takes the payment back. */
  protected async settle(entry: Entry): Promise<void> {
    try {
      if (entry.paid) await this.api.unpay(entry.id);
      else await this.api.pay(entry.id);
      this.catalog.ledgerChanged();
    } catch (error) {
      this.notifier.failed(error);
    }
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
      const file = await this.api.export(
        this.view() === 'search' ? this.filter() : this.monthFilter(),
      );
      const link = this.document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = `friendly-cash-flow-${monthKey(this.month())}.csv`;
      link.click();
      URL.revokeObjectURL(link.href);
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

  private readFilter(): EntryFilter {
    const status = this.status();
    return {
      text: this.text().trim() || undefined,
      type: this.type() ?? undefined,
      paid: status === 'all' ? undefined : status === 'paid',
      accountIds: this.accountIds(),
      categoryIds: this.categoryIds(),
      from: this.from() || undefined,
      to: this.to() || undefined,
      minValue: this.minValue() ?? undefined,
      maxValue: this.maxValue() ?? undefined,
      uncategorized: this.uncategorized() || undefined,
      transfers: this.transfersOnly() || undefined,
    };
  }

  private monthFilter(): EntryFilter {
    const { year, month } = this.month();
    const last = new Date(year, month, 0).getDate();
    const prefix = monthKey(this.month());
    return {
      from: `${prefix}-01`,
      to: `${prefix}-${last}`,
      accountIds: this.accountId() ? [this.accountId()!] : [],
    };
  }

  /** Keeps view, month and account in the address, so a reload or a shared link lands in the same place. */
  private rememberInUrl(): void {
    const month = this.view() === 'month';
    void this.router.navigate([], {
      replaceUrl: true,
      queryParams: {
        view: month ? null : 'search',
        m: month ? monthKey(this.month()) : null,
        account: month ? this.accountId() : null,
      },
    });
  }
}
