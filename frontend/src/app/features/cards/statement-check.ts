import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import {
  MAT_DIALOG_DATA,
  MatDialog,
  MatDialogModule,
  MatDialogRef,
} from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router } from '@angular/router';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../../core/api/api-error';
import { Assistant, AssistantApi } from '../../core/api/assistant.api';
import { Session } from '../../core/auth/session';
import { ApplyResult, CardsApi, ParsedStatement, StatementDoubt } from '../../core/api/cards.api';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Preferences } from '../../core/preferences';
import { EntryStateMark } from '../../shared/entry-state';
import { Icon } from '../../shared/icon';
import { CheckEntryData, CheckEntryDialog, CheckEntryResult } from './check-entry-dialog';
import {
  CheckRow,
  SECTIONS,
  changesOf,
  choicesOf,
  decided,
  decisionOf,
  rowsOf,
  sectionOf,
} from './check-rows';
import { invoiceMonth } from './pay-invoice-dialog';

export interface StatementCheckData {
  accountId: number;
  accountText: string;
  year: number;
  month: number;
}

type Step = 'source' | 'doubt' | 'review' | 'done';

const FILE_LIMIT = 5 * 1024 * 1024;
const LINE_LIMIT = 1000;
const NOTE_LIMIT = 200;

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButtonModule,
    MatDialogModule,
    MatProgressBarModule,
    NgTemplateOutlet,
    TranslocoDirective,
    EntryStateMark,
    Icon,
  ],
  templateUrl: './statement-check.html',
  styleUrl: './statement-check.scss',
})
export class StatementCheck {
  private readonly reference = inject(MatDialogRef<StatementCheck, StatementCheckData>);
  private readonly api = inject(CardsApi);
  private readonly assistants = inject(AssistantApi);
  protected readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);
  private readonly dialog = inject(MatDialog);
  private readonly catalog = inject(Catalog);
  private readonly i18n = inject(TranslocoService);
  private readonly preferences = inject(Preferences);
  protected readonly fmt = inject(Formatter);

  private readonly opened = inject<StatementCheckData>(MAT_DIALOG_DATA);
  protected readonly invoice = signal(this.opened);
  protected readonly step = signal<Step>('source');

  protected readonly file = signal<File | null>(null);
  protected readonly pasted = signal('');
  protected readonly busy = signal(false);
  protected readonly failure = signal<string | null>(null);
  protected readonly assistant = signal<Assistant | null>(null);

  protected readonly parsed = signal<ParsedStatement | null>(null);
  protected readonly doubt = signal<StatementDoubt | null>(null);
  private readonly rows = signal<CheckRow[]>([]);
  protected readonly result = signal<ApplyResult | null>(null);

  protected readonly sections = computed(() => {
    const rows = this.rows().map((row) => ({ row, changes: changesOf(row) }));
    return SECTIONS.map((name) => ({
      name,
      rows: rows.filter(({ row }) => sectionOf(row) === name),
    })).filter((section) => section.rows.length > 0);
  });
  protected readonly changeCount = computed(
    () => this.rows().filter((row) => !['same', 'elsewhere'].includes(sectionOf(row))).length,
  );
  protected readonly unread = computed(() => {
    const removes = this.rows().some((row) => sectionOf(row) === 'removed');
    return removes ? (this.parsed()?.skipped ?? 0) : 0;
  });
  protected readonly outcome = computed(() => {
    const result = this.result();
    if (!result) return [];
    return (['created', 'updated', 'settled', 'removed'] as const)
      .map((what) => ({ what, count: result[what] }))
      .filter(({ count }) => count > 0);
  });

  protected take(files: FileList | null | undefined): void {
    const file = files?.[0];
    if (!file) return;
    if (file.size > FILE_LIMIT) {
      this.failure.set(this.i18n.translate('cards.check.tooLarge'));
      return;
    }
    this.failure.set(null);
    this.file.set(file);
    this.pasted.set('');
  }

  protected drop(event: DragEvent): void {
    event.preventDefault();
    this.take(event.dataTransfer?.files);
  }

  constructor() {
    void this.assistants
      .get()
      .then((assistant) => this.assistant.set(assistant))
      .catch(() => this.assistant.set(null));
  }

  protected setUpAssistant(): void {
    this.reference.close();
    void this.router.navigate(['/settings'], { queryParams: { section: 'assistant' } });
  }

  protected paste(text: string): void {
    this.pasted.set(text);
    if (text) this.file.set(null);
  }

  protected async read(assisted = false): Promise<void> {
    const file = this.file();
    const text = this.pasted().trim();
    if (!file && !text) return;

    this.busy.set(true);
    this.failure.set(null);
    try {
      const { year, month } = this.invoice();
      const parsed = file
        ? await this.api.parseFile(file, year, month, assisted)
        : await this.api.parseText(text, year, month, assisted);
      if (parsed.lines.length === 0 || parsed.lines.length > LINE_LIMIT) {
        const nothing =
          !assisted && this.assistant()?.available
            ? 'cards.check.nothingReadTry'
            : 'cards.check.nothingRead';
        this.failure.set(
          this.i18n.translate(parsed.lines.length === 0 ? nothing : 'cards.check.tooManyLines'),
        );
        return;
      }

      this.parsed.set(parsed);
      await this.compare(parsed);
    } catch (error) {
      const refused = error instanceof ApiError ? error.field('assisted') : null;
      if (refused) this.failure.set(refused);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  private async compare(parsed: ParsedStatement, confirmed = false): Promise<void> {
    const { accountId, year, month } = this.invoice();
    const { lines, dueDate } = parsed;
    const compared = await this.api.reconcile({
      accountId,
      year,
      month,
      lines,
      dueDate,
      confirmed,
    });
    this.doubt.set(compared.doubt ?? null);
    if (compared.doubt) {
      this.step.set('doubt');
      return;
    }
    this.rows.set(rowsOf(compared));
    this.step.set('review');
    this.reference.disableClose = true;
  }

  protected async settle(doubt: StatementDoubt, other: boolean): Promise<void> {
    const parsed = this.parsed();
    if (!parsed) return;
    if (other) this.invoice.set(doubt);
    this.busy.set(true);
    try {
      await this.compare(parsed, !other);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected restart(): void {
    this.file.set(null);
    this.pasted.set('');
    this.step.set('source');
  }

  protected async apply(): Promise<void> {
    this.busy.set(true);
    try {
      const { accountId, accountText, year, month } = this.invoice();
      const note = this.i18n
        .translate('cards.check.note', {
          card: accountText,
          month: `${String(month).padStart(2, '0')}/${year}`,
        })
        .slice(0, NOTE_LIMIT);
      this.result.set(
        await this.api.apply(
          {
            accountId,
            year,
            month,
            decisions: this.rows().flatMap((row) => decisionOf(row) ?? []),
          },
          note,
        ),
      );
      this.step.set('done');
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async edit(row: CheckRow): Promise<void> {
    const result = await firstValueFrom(
      this.dialog
        .open<CheckEntryDialog, CheckEntryData, CheckEntryResult>(CheckEntryDialog, {
          data: { row, choices: choicesOf(row, this.rows()) },
          width: '860px',
          maxWidth: '96vw',
        })
        .afterClosed(),
    );
    if (result) this.rows.update((rows) => decided(rows, row, result.entry, result.after));
  }

  protected monthOf(invoice: { year: number; month: number }): string {
    return invoiceMonth(this.preferences.language(), invoice);
  }

  protected categoryName(id: number | null | undefined): string {
    return this.catalog.category(id)?.hierarchyText ?? '';
  }

  protected undo(): void {
    const operation = this.result()?.operationId;
    this.reference.close(this.opened);
    void this.router.navigate(['/settings'], { queryParams: { section: 'audit', operation } });
  }

  protected close(): void {
    this.reference.close(this.result() ? this.invoice() : undefined);
  }
}
