import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  inject,
  input,
  model,
  output,
} from '@angular/core';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { Entry, EntryFacets, EntrySort, EntryType } from '../../core/api/models';
import { fromIso } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { ACCOUNT_ICON } from '../../shared/account-types';
import { Icon, IconName } from '../../shared/icon';
import {
  AccountFilter,
  CategoryFilter,
  DescriptionFilter,
} from '../../shared/pickers/ledger-pickers';
import { StateSwitch } from '../../shared/state-switch';

interface Line {
  entry: Entry;
  /** Set when the line stands for both sides of a transfer: where the money left and where it went. */
  transfer: { from: string; to: string; toCard: boolean } | null;
  /** The balance after the line; for a transfer, after both of its sides. */
  balance: number | null;
  /** Set on the first line of a day, which is the one that shows it. */
  day: { number: string; weekday: string } | null;
  /** Set on the last line of a day: the balance the day ended with. */
  closesDay: boolean;
  accountIcon: IconName;
  category: string;
}

const NO_SELECTION: ReadonlySet<number> = new Set();

/**
 * Entries as the lines of a ledger: one line each, the same columns on every line. In a
 * statement the lines of a day share its number at the left and a switch says whether the entry
 * is settled; in a search a box picks lines to change together (Shift takes those in between).
 */
@Component({
  selector: 'fcf-entry-rows',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatSortModule,
    MatTooltipModule,
    TranslocoDirective,
    AccountFilter,
    CategoryFilter,
    DescriptionFilter,
    Icon,
    StateSwitch,
  ],
  templateUrl: './entry-rows.html',
  styleUrl: './entry-rows.scss',
  host: { '[class.statement]': '!selectable()', '[class.with-balance]': 'showBalance()' },
})
export class EntryRows {
  private readonly catalog = inject(Catalog);
  protected readonly fmt = inject(Formatter);

  readonly entries = input.required<Entry[]>();
  /** True where lines are picked for a bulk change; false where the box settles the entry. */
  readonly selectable = input(false, { transform: booleanAttribute });
  /** Ids of the picked lines. */
  readonly selection = model<ReadonlySet<number>>(NO_SELECTION);
  readonly showBalance = input(false, { transform: booleanAttribute });
  readonly readOnly = input(false);
  /**
   * On the invoice of a card nothing is paid line by line: the box says the purchase was
   * checked against the statement of the bank, and the column says so.
   */
  readonly checking = input(false, { transform: booleanAttribute });

  // What the head holds: the order of the list (in a search) and the filters that live in the
  // columns they filter.
  readonly sort = model<EntrySort>('-date');
  readonly accountIds = model<number[]>([]);
  readonly categoryIds = model<number[]>([]);
  /** Whole descriptions ticked in the list of the column. */
  readonly texts = model<string[]>([]);
  /** In a statement: turns the description, category and account headings into filters. */
  readonly filters = input(false, { transform: booleanAttribute });
  /**
   * In a statement with lines left out by a filter: the balance each day ended with, by date,
   * so that the column keeps saying the balance of the account and not of what is listed.
   */
  readonly dayBalances = input<ReadonlyMap<string, number> | null>(null);
  /** How the lines are spread over accounts, categories and descriptions; the filters list what has lines. */
  readonly facets = input<EntryFacets | null>(null);
  /** Narrows the categories offered to those of income or of expense. */
  readonly type = input<EntryType | null>(null);

  readonly opened = output<Entry>();
  readonly settled = output<Entry>();

  /** The order of the list in the terms of Material's sort: which column, and which way. */
  protected readonly sorted = computed<Sort>(() => {
    const sort = this.sort();
    const descending = sort.startsWith('-');
    return { active: descending ? sort.slice(1) : sort, direction: descending ? 'desc' : 'asc' };
  });

  protected readonly lines = computed<Line[]>(() => {
    const byDay = !this.selectable();
    const shown = byDay
      ? this.withTransfersJoined()
      : this.entries().map((entry) => this.line(entry));
    return shown.map((line, index) => {
      const date = fromIso(line.entry.date);
      const firstOfDay = byDay && shown[index - 1]?.entry.date !== line.entry.date;
      return {
        ...line,
        day: firstOfDay
          ? {
              number: String(date.getDate()).padStart(2, '0'),
              weekday: this.fmt.weekdayShort(line.entry.date),
            }
          : null,
        closesDay: byDay && shown[index + 1]?.entry.date !== line.entry.date,
      };
    });
  });

  protected readonly allPicked = computed(
    () =>
      this.entries().length > 0 && this.entries().every((entry) => this.selection().has(entry.id)),
  );
  protected readonly somePicked = computed(
    () => !this.allPicked() && this.entries().some((entry) => this.selection().has(entry.id)),
  );

  private lastPicked: number | null = null;

  /**
   * A transfer is two entries, one in each account. When both are on the list they are shown
   * as the one thing that happened: money went from here to there, and the total did not change.
   */
  private withTransfersJoined(): Line[] {
    const entries = this.entries();
    const sides = new Map<string, Entry[]>();
    for (const entry of entries) {
      if (!entry.transferId) continue;
      sides.set(entry.transferId, [...(sides.get(entry.transferId) ?? []), entry]);
    }

    const lines: Line[] = [];
    const joined = new Set<string>();
    for (const entry of entries) {
      const pair = entry.transferId ? sides.get(entry.transferId) : undefined;
      const [out, into] = [...(pair ?? [])].sort((a, b) => a.signedValue - b.signedValue);
      if (pair?.length !== 2 || out.date !== into.date) {
        lines.push(this.line(entry));
      } else if (!joined.has(entry.transferId!)) {
        joined.add(entry.transferId!);
        const last = entries.indexOf(out) > entries.indexOf(into) ? out : into;
        lines.push({
          ...this.line(out),
          balance: last.balance ?? null,
          transfer: {
            from: out.accountText ?? '',
            to: into.accountText ?? '',
            toCard: this.catalog.account(into.accountId)?.type === 'creditCard',
          },
        });
      }
    }
    return lines;
  }

  private line(entry: Entry): Line {
    return {
      entry,
      transfer: null,
      balance: entry.balance ?? null,
      day: null,
      closesDay: false,
      accountIcon: ACCOUNT_ICON[this.catalog.account(entry.accountId)?.type ?? 'general'],
      category: entry.categoryText ?? '',
    };
  }

  protected pick(entry: Entry, event: MouseEvent): void {
    const ids = this.entries().map((candidate) => candidate.id);
    const selection = new Set(this.selection());
    const picking = !selection.has(entry.id);

    const from = this.lastPicked === null ? -1 : ids.indexOf(this.lastPicked);
    const to = ids.indexOf(entry.id);
    const range =
      event.shiftKey && from >= 0
        ? ids.slice(Math.min(from, to), Math.max(from, to) + 1)
        : [entry.id];
    for (const id of range) {
      if (picking) selection.add(id);
      else selection.delete(id);
    }

    this.lastPicked = entry.id;
    this.selection.set(selection);
  }

  protected pickAll(): void {
    this.selection.set(
      this.allPicked() ? NO_SELECTION : new Set(this.entries().map((entry) => entry.id)),
    );
  }

  /** What the box of a line says and does, in words, for whoever does not see it. */
  protected sortBy({ active, direction }: Sort): void {
    this.sort.set(((direction === 'desc' ? '-' : '') + active) as EntrySort);
  }

  protected settleLabel(entry: Entry): string {
    if (this.checking()) return entry.paid ? 'cards.markUnchecked' : 'cards.markChecked';
    if (entry.paid) return 'entries.markPending';
    return entry.type === 'income' ? 'entries.markReceived' : 'entries.markPaid';
  }
}
