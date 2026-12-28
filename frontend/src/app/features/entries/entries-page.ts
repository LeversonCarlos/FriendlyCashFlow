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
import { Entry, MonthFlow } from '../../core/api/models';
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
 * ended on. The box of a line says whether it was paid; ticking it settles the entry. Finding
 * entries across months and changing many at once is the job of the search screen.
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
  protected readonly accountIds = signal<number[]>(
    (this.params.get('accounts') ?? '').split(',').map(Number).filter(Boolean),
  );
  protected readonly flow = new Loadable<MonthFlow>();

  protected readonly entries = computed(() => this.flow.value()?.entries ?? []);
  protected readonly openCount = computed(
    () => this.entries().filter((entry) => !entry.paid).length,
  );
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

    // Month and accounts stay in the address, so a reload or a shared link lands in the same place.
    effect(() => {
      void this.router.navigate([], {
        replaceUrl: true,
        queryParams: {
          m: monthKey(this.month()),
          accounts: this.accountIds().join(',') || null,
        },
      });
    });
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

  /** Ticking the box of a line settles it; unticking takes the payment back. */
  protected async settle(entry: Entry): Promise<void> {
    try {
      if (entry.paid) await this.api.unpay(entry.id);
      else await this.api.pay(entry.id);
      this.catalog.ledgerChanged();
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  protected async exportCsv(): Promise<void> {
    try {
      const file = await this.api.export({
        from: firstDay(this.month()),
        to: lastDay(this.month()),
        accountIds: this.accountIds(),
      });
      saveFile(file, `friendly-cash-flow-${monthKey(this.month())}.csv`);
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
