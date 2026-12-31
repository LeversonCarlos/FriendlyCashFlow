import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import { Entry, EntryType, IsoDate } from './models';

export type InvoiceStatus = 'empty' | 'open' | 'partial' | 'paid';

export interface Invoice {
  accountId: number;
  accountText: string;
  year: number;
  month: number;
  closingDate: IsoDate;
  closingEstimated: boolean;
  dueDate: IsoDate;
  total: number;
  paid: number;
  open: number;
  entryCount: number;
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
  amount?: number;
  date?: IsoDate;
}

export type StatementFormat = 'csv' | 'ofx' | 'text' | 'pdf' | 'assistant';

export interface StatementLine {
  date: IsoDate;
  description: string;
  amount: number;
  kind: 'purchase' | 'refund' | 'payment';
  installment?: { number: number; total: number };
  card?: string;
}

export interface ParsedStatement {
  format: StatementFormat;
  lines: StatementLine[];
  total: number;
  skipped: number;
  warnings: string[];
  dueDate?: IsoDate;
}

export interface ReconcileRequest {
  accountId: number;
  year: number;
  month: number;
  lines: StatementLine[];
  dueDate?: IsoDate;
  confirmed?: boolean;
}

export type DecisionAction = 'create' | 'settle' | 'update' | 'remove' | 'ignore';

export interface StatementDecision {
  action: DecisionAction;
  entryId?: number;
  statementText?: string;
  statementDate?: IsoDate;
  type?: EntryType;
  text?: string;
  value?: number;
  categoryId?: number;
  date?: IsoDate;
  paid?: boolean;
  card?: string;
}

export interface StatementRule {
  minValue?: number | null;
  maxValue?: number | null;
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
  changes?: {
    markPaid: boolean;
    value?: number;
    text?: string;
    categoryId?: number;
    categoryText?: string;
  };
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
  candidates?: { entry: Entry; similarity: number }[];
  owner?: { accountId: number; accountText: string };
  decision: StatementDecision;
}

export interface StatementDoubt {
  reason: 'otherInvoice' | 'fewFound';
  accountId: number;
  accountText: string;
  year: number;
  month: number;
  recorded: number;
  found: number;
}

export interface StatementReconciliation {
  accountId: number;
  year: number;
  month: number;
  dueDate: IsoDate;
  lines: ReconciledLine[];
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

  /** `assisted` sends the text to a language model outside the installation. */
  parseFile(file: File, year: number, month: number, assisted = false): Promise<ParsedStatement> {
    const form = new FormData();
    form.append('file', file);
    form.append('year', String(year));
    form.append('month', String(month));
    if (assisted) form.append('assisted', 'true');
    return firstValueFrom(this.http.post<ParsedStatement>(`${API}/statements/parse`, form));
  }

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

  rules(text: string, type: EntryType): Promise<StatementRule[]> {
    return firstValueFrom(
      this.http.get<StatementRule[]>(`${API}/statements/rules`, { params: query({ text, type }) }),
    );
  }

  saveRules(text: string, type: EntryType, rules: StatementRule[]): Promise<StatementRule[]> {
    return firstValueFrom(
      this.http.put<StatementRule[]>(`${API}/statements/rules`, { text, type, rules }),
    );
  }

  apply(body: ApplyRequest, note?: string): Promise<ApplyResult> {
    return firstValueFrom(
      this.http.post<ApplyResult>(`${API}/statements/apply`, body, {
        headers: note ? { 'X-Operation-Note': encodeURIComponent(note) } : {},
      }),
    );
  }
}
