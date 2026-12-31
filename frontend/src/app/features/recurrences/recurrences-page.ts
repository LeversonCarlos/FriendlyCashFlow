import { NgTemplateOutlet } from '@angular/common';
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
import { MatDialog } from '@angular/material/dialog';
import { TranslocoDirective } from '@jsverse/transloco';
import { RecurrencesApi } from '../../core/api/ledger.api';
import { FixedBillSuggestion, Recurrence } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Icon } from '../../shared/icon';
import { ListCard } from '../../shared/list-card';
import { LoadState } from '../../shared/load-state';
import { fold } from '../../shared/pickers/option';
import { SeriesDialog } from './series-dialog';

/** How many of the series that are over come at a time. */
const PAGE = 20;
/** How long the typing has to stop before the series that are over are asked for again. */
const TYPING_PAUSE = 250;

interface Findable {
  text: string;
  categoryText?: string | null;
  accountText?: string | null;
}

/** The lines that have every word typed, in the description, the category or the account. */
function found<T extends Findable>(items: T[], typed: string): T[] {
  const words = fold(typed).split(' ').filter(Boolean);
  if (words.length === 0) return items;
  return items.filter((item) => {
    const where = fold(`${item.text} ${item.categoryText ?? ''} ${item.accountText ?? ''}`);
    return words.every((word) => where.includes(word));
  });
}

/**
 * What repeats, a list for each kind: fixed bills with no end and the bills that could be one
 * on one side, purchases paid in installments and the series that are over on the other. Every
 * list has the same head and scrolls by itself. A line opens its series.
 */
@Component({
  selector: 'fcf-recurrences-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, MatButtonModule, TranslocoDirective, Icon, ListCard, LoadState],
  templateUrl: './recurrences-page.html',
  styles: `
    @use 'styles/viewport';

    // Two columns of lists where the window has room for them.
    .board,
    .column {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: 0 40px;
      align-items: start;
    }
    @include viewport.beyond-medium {
      .board.two {
        grid-template-columns: repeat(2, minmax(0, 1fr));
      }
    }
    .name {
      display: flex;
      align-items: baseline;
      gap: 8px;
      min-width: 0;
    }
    .name .title {
      min-width: 0;
    }
    // A phone has no room for a long name in one line: it takes two, and is read whole.
    @include viewport.phone {
      .name {
        flex-wrap: wrap;
        gap: 0 8px;
      }
      .name .title {
        overflow: visible;
        text-align: start;
        white-space: normal;
      }
    }
    .meta {
      flex-wrap: wrap;
    }
    .amounts {
      display: flex;
      flex: none;
      flex-direction: column;
      align-items: flex-end;
      line-height: 1.3;
    }
    // The value and what to do with the bill: side by side, or one under the other on a phone.
    .amounts.offer {
      flex-direction: row;
      align-items: center;
      gap: 8px;

      // The words of the button end where the list does.
      button {
        margin-right: -12px;
      }

      @include viewport.phone {
        flex-direction: column;
        align-items: flex-end;
        gap: 0;
      }
    }
    .more {
      display: flex;
      justify-content: center;
      padding: 8px;
      border-top: 1px solid var(--fcf-line);
    }
  `,
})
export class RecurrencesPage {
  private readonly api = inject(RecurrencesApi);
  private readonly notifier = inject(Notifier);
  private readonly dialog = inject(MatDialog);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  protected readonly today = today();
  /** A list that fits in the card without scrolling needs no field to find a line in it. */
  protected readonly searchFrom = 6;
  protected readonly series = new Loadable<Recurrence[]>();

  protected readonly fixedOpen = signal(true);
  protected readonly fixedSearch = signal('');
  protected readonly installmentsOpen = signal(true);
  protected readonly installmentsSearch = signal('');

  protected readonly suggestions = signal<FixedBillSuggestion[]>([]);
  protected readonly suggestionsOpen = signal(false);
  protected readonly suggestionsSearch = signal('');
  protected readonly suggestionsShown = computed(() =>
    found(this.suggestions(), this.suggestionsSearch()),
  );
  /** The bill being made fixed, while the server schedules it. */
  protected readonly making = signal<number | null>(null);

  protected readonly ended = signal<Recurrence[]>([]);
  protected readonly endedTotal = signal(0);
  protected readonly endedOpen = signal(false);
  protected readonly endedSearch = signal('');
  /** Whether any series is over, whatever is typed in the field of that card. */
  protected readonly hasEnded = signal(false);
  protected readonly loadingMore = signal(false);
  private endedAsked = '';
  private endedRequest = 0;

  protected readonly fixed = computed(() =>
    (this.series.value() ?? []).filter((item) => item.openEnded),
  );
  protected readonly installments = computed(() =>
    (this.series.value() ?? []).filter((item) => !item.openEnded),
  );
  protected readonly fixedShown = computed(() => found(this.fixed(), this.fixedSearch()));
  protected readonly installmentsShown = computed(() =>
    found(this.installments(), this.installmentsSearch()),
  );
  protected readonly hasFixed = computed(
    () => this.fixed().length > 0 || this.suggestions().length > 0,
  );
  protected readonly hasInstallments = computed(
    () => this.installments().length > 0 || this.hasEnded(),
  );
  private readonly expenses = computed(() =>
    (this.series.value() ?? []).filter((item) => item.type === 'expense'),
  );
  protected readonly fixedMonthly = computed(() =>
    this.expenses()
      .filter((item) => item.openEnded)
      .reduce((sum, item) => sum + item.monthlyValue, 0),
  );
  protected readonly installmentsMonthly = computed(() =>
    this.expenses()
      .filter((item) => !item.openEnded)
      .reduce((sum, item) => sum + item.monthlyValue, 0),
  );
  protected readonly installmentsRemaining = computed(() =>
    this.expenses()
      .filter((item) => !item.openEnded)
      .reduce((sum, item) => sum + item.remainingValue, 0),
  );

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      untracked(() => this.reload());
    });
    // The series that are over are found by the server, once the typing stops.
    effect((onCleanup) => {
      if (this.endedSearch() === this.endedAsked) return;
      const timer = setTimeout(
        () => this.loadEnded(0, PAGE).catch((error) => this.notifier.failed(error)),
        TYPING_PAUSE,
      );
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected reload(): void {
    void this.series.load(() => this.api.list());
    // What was already brought stays on screen after a change, up to what one request brings.
    this.loadEnded(0, Math.max(PAGE, this.ended().length)).catch(() => undefined);
    if (this.session.canEdit()) {
      this.api.suggestions().then(
        (found) => this.suggestions.set(found),
        () => this.suggestions.set([]),
      );
    }
  }

  protected async moreEnded(): Promise<void> {
    this.loadingMore.set(true);
    try {
      await this.loadEnded(this.ended().length, PAGE);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.loadingMore.set(false);
    }
  }

  private async loadEnded(skip: number, take: number): Promise<void> {
    const text = this.endedSearch().trim();
    const request = ++this.endedRequest;
    this.endedAsked = this.endedSearch();
    const page = await this.api.ended(skip, take, text);
    // An answer that comes after a newer question was asked is about what is no longer typed.
    if (request !== this.endedRequest) return;
    this.endedTotal.set(page.total);
    this.ended.set(skip > 0 ? [...this.ended(), ...page.items] : page.items);
    if (!text || page.total > 0) this.hasEnded.set(page.total > 0);
  }

  /**
   * A click on the line: the series opens to be changed. Its value, how long it goes on, an end
   * right now; also for one that is already over, which can go on again.
   */
  protected open(item: Recurrence): void {
    if (!this.session.canEdit()) return;
    this.dialog
      .open<SeriesDialog, Recurrence, boolean>(SeriesDialog, { data: item, width: '460px' })
      .afterClosed()
      .subscribe((saved) => saved && this.catalog.ledgerChanged());
  }

  /** The bill goes on by itself from its latest entry, and moves to the card of the fixed ones. */
  protected async makeFixed(bill: FixedBillSuggestion): Promise<void> {
    this.making.set(bill.patternId);
    try {
      await this.api.makeFixed(bill.patternId);
      this.notifier.done('recurrences.suggest.done');
      this.catalog.ledgerChanged();
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.making.set(null);
    }
  }
}
