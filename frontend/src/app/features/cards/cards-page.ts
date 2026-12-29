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
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { CardsApi, Invoice, InvoiceDetail, InvoicePayment } from '../../core/api/cards.api';
import { EntriesApi } from '../../core/api/ledger.api';
import { AccountType, Entry } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { monthOf } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { roundCents } from '../../core/format/money';
import {
  DateRange,
  monthRange,
  rangeFromParams,
  rangeParams,
  singleMonth,
  toWholeMonths,
} from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { PeriodPicker } from '../../shared/period-picker';
import { AccountPicker } from '../../shared/pickers/ledger-pickers';
import { EntryEditor } from '../entries/entry-editor';
import { EntryRows } from '../entries/entry-rows';
import { PayInvoiceDialog } from './pay-invoice-dialog';
import { StatementCheck, StatementCheckData } from './statement-check';

/**
 * Credit cards, seen the way the bank presents them: the invoice of a month, what was already
 * paid of it and what is still open. Paying it and checking it against the statement of the
 * bank start here; underneath, a payment is a transfer from an account into the card.
 */
@Component({
  selector: 'fcf-cards-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    RouterLink,
    MatButtonModule,
    MatMenuModule,
    TranslocoDirective,
    AccountPicker,
    EntryRows,
    Icon,
    LoadState,
    PeriodPicker,
  ],
  templateUrl: './cards-page.html',
  styleUrl: './cards-page.scss',
})
export class CardsPage {
  private readonly api = inject(CardsApi);
  private readonly entries = inject(EntriesApi);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly editor = inject(EntryEditor);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  /** The months the invoices fall due in: one, unless a longer period is chosen. */
  protected readonly range = signal<DateRange>(toWholeMonths(rangeFromParams(this.params)));
  /** The month on screen, while the period is one: its invoice is then shown whole. */
  protected readonly month = computed(() => singleMonth(this.range()));
  protected readonly chosen = signal<number | null>(Number(this.params.get('card')) || null);
  protected readonly cardTypes: AccountType[] = ['creditCard'];

  protected readonly cards = computed(() =>
    this.catalog.activeAccounts().filter((account) => account.type === 'creditCard'),
  );
  /** The card picked, or the first one until the person picks. */
  protected readonly cardId = computed(() => {
    const chosen = this.chosen();
    const isCard = chosen !== null && this.catalog.account(chosen)?.type === 'creditCard';
    return isCard ? chosen : (this.cards()[0]?.id ?? null);
  });

  protected readonly invoice = new Loadable<InvoiceDetail>();
  /** The invoice on screen, once it is the one of the card and month in the bar. */
  protected readonly shown = computed(() => {
    const invoice = this.invoice.value();
    const wanted = this.month();
    const current =
      wanted !== null &&
      invoice?.accountId === this.cardId() &&
      invoice.year === wanted.year &&
      invoice.month === wanted.month;
    return current ? invoice : null;
  });

  /** Over a longer period: the invoices that fall due in it, one line each, the oldest first. */
  protected readonly invoices = new Loadable<Invoice[]>();
  protected readonly listed = computed(() =>
    this.month() === null
      ? (this.invoices.value() ?? []).filter((invoice) => invoice.accountId === this.cardId())
      : null,
  );
  protected readonly listedTotal = computed(() =>
    roundCents((this.listed() ?? []).reduce((sum, invoice) => sum + invoice.total, 0)),
  );
  protected readonly listedOpen = computed(() =>
    roundCents((this.listed() ?? []).reduce((sum, invoice) => sum + invoice.open, 0)),
  );
  protected readonly listedOverdue = computed(() =>
    (this.listed() ?? []).some((invoice) => invoice.overdue),
  );
  protected readonly status = computed(() => {
    const invoice = this.shown();
    return invoice?.overdue ? 'overdue' : (invoice?.status ?? 'empty');
  });

  /** Paid in part: what is left of the invoice is then what its figure says. */
  protected readonly partial = computed(() => {
    const invoice = this.shown();
    return !!invoice && invoice.paid > 0 && invoice.open > 0;
  });

  constructor() {
    // A purchase added from here goes to the card and to the invoice in view.
    this.editor.startFrom(() => ({ accountId: this.cardId(), range: this.range() }));
    effect(() => {
      this.catalog.ledgerRevision();
      const month = this.month();
      const range = this.range();
      const cardId = this.cardId();
      if (cardId === null) return;
      untracked(() => {
        if (month) {
          void this.invoice.load(() => this.api.invoice(cardId, month.year, month.month));
        } else {
          void this.invoices.load(() => this.invoicesOf(cardId, range));
        }
      });
    });

    // Card and month stay in the address, so a reload or a shared link lands in the same place.
    effect(() => {
      void this.router.navigate([], {
        replaceUrl: true,
        queryParams: { card: this.cardId(), ...rangeParams(this.range()) },
      });
    });
  }

  protected reload(): void {
    this.range.update((range) => ({ ...range }));
  }

  /** The invoices of a card that fall due between two months, asked for a year at a time. */
  private async invoicesOf(cardId: number, { from, to }: DateRange): Promise<Invoice[]> {
    const first = monthOf(from);
    const last = monthOf(to);
    const years = Array.from({ length: last.year - first.year + 1 }, (_, i) => first.year + i);
    const byYear = await Promise.all(years.map((year) => this.api.invoices(cardId, year)));
    const key = (year: number, month: number) => year * 12 + month;
    return byYear
      .flat()
      .filter((invoice) => {
        const at = key(invoice.year, invoice.month);
        return at >= key(first.year, first.month) && at <= key(last.year, last.month);
      })
      .sort((a, b) => key(a.year, a.month) - key(b.year, b.month));
  }

  /** A line of the list of invoices opens that invoice: the period becomes its month. */
  protected openInvoice(invoice: Invoice): void {
    this.range.set(monthRange({ year: invoice.year, month: invoice.month }));
  }

  protected open(entry: Entry): void {
    if (this.session.canEdit()) void this.editor.edit(entry);
  }

  /**
   * Ticking the box of a purchase says it was checked against the statement; unticking takes
   * that back. The purchase stays on the day its invoice is due either way.
   */
  protected async settle(entry: Entry): Promise<void> {
    try {
      if (entry.paid) await this.entries.unpay(entry.id);
      else await this.entries.pay(entry.id);
      this.catalog.ledgerChanged();
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  protected openPayment(payment: InvoicePayment): void {
    if (this.session.canEdit()) void this.editor.transfer({ transferId: payment.transferId });
  }

  protected async pay(invoice: InvoiceDetail): Promise<void> {
    const paid = await firstValueFrom(
      this.dialog
        .open<PayInvoiceDialog, InvoiceDetail, boolean>(PayInvoiceDialog, {
          data: invoice,
          width: '480px',
        })
        .afterClosed(),
    );
    if (paid) this.catalog.ledgerChanged();
  }

  protected async check(invoice: InvoiceDetail): Promise<void> {
    const applied = await firstValueFrom(
      this.dialog
        .open<StatementCheck, StatementCheckData, boolean>(StatementCheck, {
          data: {
            accountId: invoice.accountId,
            accountText: invoice.accountText,
            year: invoice.year,
            month: invoice.month,
          },
          width: 'min(1080px, 96vw)',
          maxWidth: '96vw',
        })
        .afterClosed(),
    );
    if (applied) this.catalog.ledgerChanged();
  }
}
