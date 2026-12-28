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
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { CardsApi, InvoiceDetail, InvoicePayment } from '../../core/api/cards.api';
import { EntriesApi } from '../../core/api/ledger.api';
import { Entry } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { YearMonth, currentMonth, monthKey, parseMonthKey } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { MonthPicker } from '../../shared/month-picker';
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
    RouterLink,
    MatButtonModule,
    TranslocoDirective,
    EntryRows,
    Icon,
    LoadState,
    MonthPicker,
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

  /** The month the invoice falls due in. */
  protected readonly month = signal<YearMonth>(
    parseMonthKey(this.params.get('m')) ?? currentMonth(),
  );
  protected readonly chosen = signal<number | null>(Number(this.params.get('card')) || null);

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
    const { year, month } = this.month();
    const current =
      invoice?.accountId === this.cardId() && invoice.year === year && invoice.month === month;
    return current ? invoice : null;
  });
  protected readonly status = computed(() => {
    const invoice = this.shown();
    return invoice?.overdue ? 'overdue' : (invoice?.status ?? 'empty');
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const { year, month } = this.month();
      const cardId = this.cardId();
      if (cardId === null) return;
      untracked(() => void this.invoice.load(() => this.api.invoice(cardId, year, month)));
    });

    // Card and month stay in the address, so a reload or a shared link lands in the same place.
    effect(() => {
      void this.router.navigate([], {
        replaceUrl: true,
        queryParams: { card: this.cardId(), m: monthKey(this.month()) },
      });
    });
  }

  protected reload(): void {
    this.month.update((month) => ({ ...month }));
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
