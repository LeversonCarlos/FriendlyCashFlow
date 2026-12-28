import {
  ChangeDetectionStrategy,
  Component,
  WritableSignal,
  computed,
  inject,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router } from '@angular/router';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { Assistant, AssistantApi } from '../../core/api/assistant.api';
import { Session } from '../../core/auth/session';
import {
  ApplyResult,
  CardsApi,
  ParsedStatement,
  ReconciledLine,
  StatementDecision,
  StatementReconciliation,
} from '../../core/api/cards.api';
import { Entry } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { Notifier } from '../../core/notifier';
import { Preferences } from '../../core/preferences';
import { Icon } from '../../shared/icon';
import { CategoryPicker } from '../../shared/pickers/ledger-pickers';
import { EntryEditor } from '../entries/entry-editor';
import { invoiceMonth } from './pay-invoice-dialog';

export interface StatementCheckData {
  accountId: number;
  accountText: string;
  year: number;
  month: number;
}

type Step = 'source' | 'review' | 'done';

/** A line of the statement with what the person decided about it. */
interface Row {
  line: ReconciledLine;
  /** Unticked, the line is left alone. */
  on: WritableSignal<boolean>;
  /** The description a new entry gets. */
  text: WritableSignal<string>;
  categoryId: WritableSignal<number | null>;
  /** For a doubtful line: `ignore`, `create`, or the id of the entry it is. */
  choice: WritableSignal<string>;
}

const STEPS: Step[] = ['source', 'review', 'done'];
/** The limits the API enforces, checked here so the person hears it before waiting for an upload. */
const FILE_LIMIT = 5 * 1024 * 1024;
const LINE_LIMIT = 1000;
const NOTE_LIMIT = 200;

/**
 * Checks the invoice against the statement the bank issued. The file (or its text) is read
 * and set against what is already recorded; the person reviews line by line what will be
 * confirmed, created or left alone; and only then is everything recorded, as one round that
 * can be undone whole.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButtonModule,
    MatDialogModule,
    MatProgressBarModule,
    TranslocoDirective,
    CategoryPicker,
    Icon,
  ],
  templateUrl: './statement-check.html',
  styleUrl: './statement-check.scss',
})
export class StatementCheck {
  private readonly reference = inject(MatDialogRef<StatementCheck, boolean>);
  private readonly api = inject(CardsApi);
  private readonly assistants = inject(AssistantApi);
  protected readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);
  private readonly editor = inject(EntryEditor);
  private readonly i18n = inject(TranslocoService);
  protected readonly data = inject<StatementCheckData>(MAT_DIALOG_DATA);
  protected readonly fmt = inject(Formatter);

  protected readonly steps = STEPS;
  protected readonly month = invoiceMonth(inject(Preferences).language(), this.data);
  protected readonly step = signal<Step>('source');

  protected readonly file = signal<File | null>(null);
  protected readonly pasted = signal('');
  protected readonly busy = signal(false);
  protected readonly failure = signal<string | null>(null);
  /**
   * The language model of the workspace, when there is one. Reading with it is always a
   * separate button that names where the text goes: it is never what happens by default.
   */
  protected readonly assistant = signal<Assistant | null>(null);

  protected readonly parsed = signal<ParsedStatement | null>(null);
  protected readonly reconciliation = signal<StatementReconciliation | null>(null);
  protected readonly rows = signal<Row[]>([]);
  protected readonly result = signal<ApplyResult | null>(null);

  private readonly decisions = computed(() => this.rows().map((row) => this.decide(row)));
  protected readonly changeCount = computed(
    () => this.decisions().filter((decision) => decision.action !== 'ignore').length,
  );

  protected stepIndex(step: Step): number {
    return STEPS.indexOf(step);
  }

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

  /** Leaves the check to go and set the language model. */
  protected setUpAssistant(): void {
    this.reference.close(false);
    void this.router.navigate(['/settings'], { queryParams: { section: 'assistant' } });
  }

  protected paste(text: string): void {
    this.pasted.set(text);
    if (text) this.file.set(null);
  }

  /**
   * Reads the statement and sets it against the invoice. Nothing is recorded by this.
   * `assisted` hands the text to the language model in place of the rules.
   */
  protected async read(assisted = false): Promise<void> {
    const file = this.file();
    const text = this.pasted().trim();
    if (!file && !text) return;

    this.busy.set(true);
    this.failure.set(null);
    try {
      const { accountId, year, month } = this.data;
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

      const reconciliation = await this.api.reconcile({
        accountId,
        year,
        month,
        lines: parsed.lines,
      });
      this.parsed.set(parsed);
      this.reconciliation.set(reconciliation);
      this.rows.set(reconciliation.lines.map((line) => this.row(line)));
      this.step.set('review');
      // A click outside must not throw the review away; from here on only the buttons close it.
      this.reference.disableClose = true;
    } catch (error) {
      // A reading the model could not make is said here, next to the button that asked for it.
      const refused = error instanceof ApiError ? error.field('assisted') : null;
      if (refused) this.failure.set(refused);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async apply(): Promise<void> {
    this.busy.set(true);
    try {
      const { accountId, accountText, year, month } = this.data;
      const note = this.i18n
        .translate('cards.check.note', {
          card: accountText,
          month: `${String(month).padStart(2, '0')}/${year}`,
        })
        .slice(0, NOTE_LIMIT);
      this.result.set(
        await this.api.apply({ accountId, year, month, decisions: this.decisions() }, note),
      );
      this.step.set('done');
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected open(entry: Entry): void {
    void this.editor.edit(entry);
  }

  /** Takes the person to the round in the audit trail, where it can be undone whole. */
  protected undo(): void {
    const operation = this.result()?.operationId;
    this.close();
    void this.router.navigate(['/settings'], { queryParams: { section: 'audit', operation } });
  }

  protected close(): void {
    this.reference.close(this.result() !== null);
  }

  private row(line: ReconciledLine): Row {
    return {
      line,
      on: signal(line.status === 'matched' || line.status === 'new'),
      text: signal(line.proposal?.text ?? line.line.description),
      categoryId: signal(line.proposal?.categoryId ?? null),
      choice: signal('ignore'),
    };
  }

  /**
   * What is sent for a line. The API already suggests a decision for each one; it is kept
   * whenever it says the same thing the person left on screen, so both sides agree on the rest.
   */
  private decide(row: Row): StatementDecision {
    const { line, status, entry, changes, proposal, decision } = row.line;
    const statementText = line.description;

    if (status === 'matched' && entry && row.on()) {
      if (decision.action === 'settle' || decision.action === 'update') {
        return { ...decision, entryId: entry.id, statementText };
      }
      const { value, text, categoryId } = changes ?? {};
      const changed = value !== undefined || text !== undefined || categoryId !== undefined;
      return changed
        ? { action: 'update', entryId: entry.id, statementText, value, text, categoryId }
        : { action: 'settle', entryId: entry.id, statementText };
    }

    if (status === 'new' && proposal && row.on()) {
      return {
        type: proposal.type,
        value: proposal.value,
        date: proposal.dueDate,
        ...(decision.action === 'create' ? decision : {}),
        action: 'create',
        statementText,
        text: row.text().trim() || proposal.text,
        // Cleared on screen, the category is left out: the entry is created without one.
        categoryId: row.categoryId() ?? undefined,
      };
    }

    if (status === 'ambiguous' && row.choice() === 'create') {
      return {
        action: 'create',
        statementText,
        // On a card, money that comes back is a refund.
        type: line.amount < 0 ? 'income' : 'expense',
        text: line.description,
        value: Math.abs(line.amount),
        date: this.reconciliation()?.dueDate,
      };
    }

    if (status === 'ambiguous' && row.choice() !== 'ignore') {
      return { action: 'settle', entryId: Number(row.choice()), statementText };
    }

    return { action: 'ignore' };
  }
}
