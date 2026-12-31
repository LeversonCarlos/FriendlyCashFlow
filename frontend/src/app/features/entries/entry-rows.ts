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
import { Entry, EntryFacets, EntrySort, EntryState, EntryType } from '../../core/api/models';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Preferences } from '../../core/preferences';
import { ACCOUNT_ICON } from '../../shared/account-types';
import { EntryStateMark } from '../../shared/entry-state';
import { Icon, IconName } from '../../shared/icon';
import {
  AccountFilter,
  CategoryFilter,
  DescriptionFilter,
  StateFilter,
} from '../../shared/pickers/ledger-pickers';

interface Line {
  entry: Entry;
  transfer: { from: string; to: string; toCard: boolean } | null;
  balance: number | null;
  day: { number: string; beside: string; today: boolean; balance: number | null } | null;
  closesDay: boolean;
  accountIcon: IconName;
  category: string;
}

const NO_SELECTION: ReadonlySet<number> = new Set();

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
    StateFilter,
    EntryStateMark,
    Icon,
  ],
  templateUrl: './entry-rows.html',
  styleUrl: './entry-rows.scss',
  host: {
    '[class.statement]': '!selectable()',
    '[class.with-balance]': 'showBalance()',
    '[class.one-account]': 'oneAccount()',
  },
})
export class EntryRows {
  private readonly catalog = inject(Catalog);
  private readonly preferences = inject(Preferences);
  protected readonly fmt = inject(Formatter);

  readonly entries = input.required<Entry[]>();
  readonly selectable = input(false, { transform: booleanAttribute });
  readonly selection = model<ReadonlySet<number>>(NO_SELECTION);
  readonly showBalance = input(false, { transform: booleanAttribute });
  readonly readOnly = input(false);
  readonly oneAccount = input(false, { transform: booleanAttribute });

  readonly sort = model<EntrySort>('-date');
  readonly accountIds = model<number[]>([]);
  readonly categoryIds = model<number[]>([]);
  readonly texts = model<string[]>([]);
  readonly status = model<EntryState>('all');
  readonly days = input<'day' | 'month' | 'year'>('day');
  readonly filters = input(false, { transform: booleanAttribute });
  readonly dayBalances = input<ReadonlyMap<string, number> | null>(null);
  readonly facets = input<EntryFacets | null>(null);
  readonly type = input<EntryType | null>(null);

  readonly opened = output<Entry>();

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
    const closing = new Map(shown.map((line) => [line.entry.date, line.balance]));
    const now = today();
    return shown.map((line, index) => {
      const date = line.entry.date;
      const firstOfDay = byDay && shown[index - 1]?.entry.date !== date;
      return {
        ...line,
        day: firstOfDay
          ? {
              number: date.slice(8),
              beside: this.fmt.besideDay(date, this.days()),
              today: date === now,
              balance: this.dayBalances()?.get(date) ?? closing.get(date) ?? null,
            }
          : null,
        closesDay: byDay && shown[index + 1]?.entry.date !== date,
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

  protected sortBy({ active, direction }: Sort): void {
    this.sort.set(((direction === 'desc' ? '-' : '') + active) as EntrySort);
  }

  protected leftOut(entry: Entry): boolean {
    return entry.accountActive === false && !this.preferences.countInactive();
  }
}
