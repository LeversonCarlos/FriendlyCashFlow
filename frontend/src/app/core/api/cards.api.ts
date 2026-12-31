import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import { Entry, EntryType, IsoDate } from './models';

export type InvoiceStatus = 'empty' | 'open' | 'partial' | 'paid';

/** The invoice of a credit card: every purchase that falls due in one month. */
export interface Invoice {
  accountId: number;
  accountText: string;
  year: number;
  month: number;
  closingDate: IsoDate;
  /** The card has no closing day on record, so the date is a guess from the due date. */
  closingEstimated: boolean;
  dueDate: IsoDate;
  /** Purchases minus refunds. */
  total: number;
  /** What was transferred into the card during the cycle of this invoice. */
  paid: number;
  open: number;
  entryCount: number;
  /** Entries not yet confirmed against the statement of the bank. */
  pendingCount: number;
  status: InvoiceStatus;
  overdue: boolean;
}

export interface InvoicePayment {
  transferId: string;
  date: IsoDate;
  fromAccountId: number;
  fromAccountText: string;
  value: number;
}

export interface InvoiceDetail extends Invoice {
  entries: Entry[];
  payments: InvoicePayment[];
}

export interface PayInvoiceRequest {
  fromAccountId: number;
  /** Left out, the whole open amount is paid. */
  amount?: number;
  date?: IsoDate;
}

/** How the statement was read: by the rules, from one of these formats, or by the language model. */
export type StatementFormat = 'csv' | 'ofx' | 'text' | 'pdf' | 'assistant';

/** One movement read from the statement the bank issued. */
export interface StatementLine {
  date: IsoDate;
  description: string;
  /** Positive for a purchase, negative for a refund or a payment. */
  amount: number;
  kind: 'purchase' | 'refund' | 'payment';
  installment?: { number: number; total: number };
  /** The last four digits of the card, when the statement prints them. */
  card?: string;
}

export interface ParsedStatement {
  format: StatementFormat;
  lines: StatementLine[];
  total: number;
  /** Lines of the file that did not look like a movement. */
  skipped: number;
  warnings: string[];
  /** The due date the invoice prints, when it does. */
  dueDate?: IsoDate;
}

export interface ReconcileRequest {
  accountId: number;
  year: number;
  month: number;
  lines: StatementLine[];
  /** The one the invoice prints: what says best which month it is of. */
  dueDate?: IsoDate;
  /** The person said it is the statement of this invoice: it is not asked again. */
  confirmed?: boolean;
}

export type DecisionAction = 'create' | 'settle' | 'update' | 'remove' | 'ignore';

/** What to do with one line of the statement. */
export interface StatementDecision {
  action: DecisionAction;
  entryId?: number;
  /** The description as the bank wrote it: remembered, so the next statement recognises it. */
  statementText?: string;
  /** The day of the movement on the statement: with the value, what tells one use of the description from another. */
  statementDate?: IsoDate;
  type?: EntryType;
  text?: string;
  value?: number;
  categoryId?: number;
  date?: IsoDate;
  /** Whether the entry ends up paid; left out, it does. */
  paid?: boolean;
  /** The digits of the card on the statement: remembered, so the next one is known to be of this card. */
  card?: string;
}

/** What a description of the statement means, for some values and days of the week. */
export interface StatementRule {
  /** From this value on; any when absent. */
  minValue?: number | null;
  /** Up to this value, included; any when absent. */
  maxValue?: number | null;
  /** From 0 (Sunday) to 6 (Saturday). */
  days: number[];
  text: string;
  categoryId?: number | null;
  categoryText?: string | null;
}

export interface ReconciledLine {
  index: number;
  line: StatementLine;
  status: 'matched' | 'new' | 'ambiguous' | 'elsewhere' | 'ignored';
  reason?: 'payment';
  entry?: Entry;
  similarity?: number;
  /** For a matched line: what applying it would change in the entry. */
  changes?: {
    markPaid: boolean;
    value?: number;
    text?: string;
    categoryId?: number;
    categoryText?: string;
  };
  /** For a new line: the entry that would be created. */
  proposal?: {
    type: EntryType;
    text: string;
    value: number;
    dueDate: IsoDate;
    categoryId?: number;
    categoryText?: string;
    confidence: number;
    source: 'rule' | 'alias' | 'pattern' | 'none';
  };
  /** For an ambiguous line: the entries it could be. */
  candidates?: { entry: Entry; similarity: number }[];
  /** For a line of another card that comes in the same invoice: that card. Its entry, if any, is there. */
  owner?: { accountId: number; accountText: string };
  decision: StatementDecision;
}

/** Why the statement may not be the one of the invoice it was sent for. */
export interface StatementDoubt {
  /** It seems to be the invoice given here; or it has too little of what this one has recorded. */
  reason: 'otherInvoice' | 'fewFound';
  accountId: number;
  accountText: string;
  year: number;
  month: number;
  recorded: number;
  found: number;
}

/** The statement set against the invoice. A proposal: nothing is recorded by asking for it. */
export interface StatementReconciliation {
  accountId: number;
  year: number;
  month: number;
  dueDate: IsoDate;
  lines: ReconciledLine[];
  /** Entries of the invoice that the statement does not have. */
  missing: Entry[];
  summary: {
    lines: number;
    matched: number;
    new: number;
    ambiguous: number;
    ignored: number;
    elsewhere: number;
    statementTotal: number;
    invoiceTotal: number;
    difference: number;
  };
  doubt?: StatementDoubt;
}

export interface ApplyRequest {
  accountId: number;
  year: number;
  month: number;
  decisions: StatementDecision[];
}

export interface ApplyResult {
  /** The round everything was recorded under; undoing it reverts the whole statement. */
  operationId: string;
  created: number;
  settled: number;
  updated: number;
  removed: number;
  ignored: number;
  invoice?: InvoiceDetail;
}

@Injectable({ providedIn: 'root' })
export class CardsApi {
  private readonly http = inject(HttpClient);

  /** The months of a year in which the card has purchases or payments. */
  invoices(accountId: number, year: number): Promise<Invoice[]> {
    return firstValueFrom(
      this.http.get<Invoice[]>(`${API}/accounts/${accountId}/invoices`, {
        params: query({ year }),
      }),
    );
  }

  invoice(accountId: number, year: number, month: number): Promise<InvoiceDetail> {
    return firstValueFrom(
      this.http.get<InvoiceDetail>(`${API}/accounts/${accountId}/invoices/${year}/${month}`),
    );
  }

  pay(
    accountId: number,
    year: number,
    month: number,
    body: PayInvoiceRequest,
  ): Promise<InvoiceDetail> {
    return firstValueFrom(
      this.http.post<InvoiceDetail>(
        `${API}/accounts/${accountId}/invoices/${year}/${month}/pay`,
        body,
      ),
    );
  }

  /**
   * Reads a statement file. The invoice month gives the year to dates written without one.
   * `assisted` hands the text to the language model of the workspace in place of the rules:
   * only when the person asks, because the text then leaves the installation.
   */
  parseFile(file: File, year: number, month: number, assisted = false): Promise<ParsedStatement> {
    const form = new FormData();
    form.append('file', file);
    form.append('year', String(year));
    form.append('month', String(month));
    if (assisted) form.append('assisted', 'true');
    return firstValueFrom(this.http.post<ParsedStatement>(`${API}/statements/parse`, form));
  }

  /** Reads a statement pasted as text, e.g. copied from the PDF of the bank. */
  parseText(text: string, year: number, month: number, assisted = false): Promise<ParsedStatement> {
    return firstValueFrom(
      this.http.post<ParsedStatement>(`${API}/statements/parse`, { text, year, month, assisted }),
    );
  }

  reconcile(body: ReconcileRequest): Promise<StatementReconciliation> {
    return firstValueFrom(
      this.http.post<StatementReconciliation>(`${API}/statements/reconcile`, body),
    );
  }

  /** What a description means: the rules written for it, or the ones that follow from what was recorded. */
  rules(text: string, type: EntryType): Promise<StatementRule[]> {
    return firstValueFrom(
      this.http.get<StatementRule[]>(`${API}/statements/rules`, { params: query({ text, type }) }),
    );
  }

  /** Puts these rules in place of the ones the description has. */
  saveRules(text: string, type: EntryType, rules: StatementRule[]): Promise<StatementRule[]> {
    return firstValueFrom(
      this.http.put<StatementRule[]>(`${API}/statements/rules`, { text, type, rules }),
    );
  }

  /** Records the decisions as one round. The note names the round in the audit trail. */
  apply(body: ApplyRequest, note?: string): Promise<ApplyResult> {
    return firstValueFrom(
      this.http.post<ApplyResult>(`${API}/statements/apply`, body, {
        // Headers only carry ASCII; the API decodes the percent-encoding.
        headers: note ? { 'X-Operation-Note': encodeURIComponent(note) } : {},
      }),
    );
  }
}
