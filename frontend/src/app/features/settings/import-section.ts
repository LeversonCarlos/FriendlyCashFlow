import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { EntriesApi } from '../../core/api/ledger.api';
import { ImportResult } from '../../core/api/models';
import { ImportApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Icon } from '../../shared/icon';

const COLUMNS = [
  'CategoryText',
  'Description',
  'DueDate',
  'Value',
  'IsPaid',
  'AccountsText',
  'AccountsType',
  'AccountsDueDay',
  'AccountsActive',
  'RecurrencyID',
  'RecurrencyItem',
  'RecurrencyTotal',
  'PatternID',
  'TransferID',
];

/**
 * Brings the history in from a CSV file, in three steps: choose the file, check what it would
 * create, confirm. The same layout is what "export" writes, so it also restores a backup.
 */
@Component({
  selector: 'fcf-import-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatProgressBarModule, TranslocoDirective, Icon],
  templateUrl: './import-section.html',
  styleUrl: './import-section.scss',
})
export class ImportSection {
  private readonly api = inject(ImportApi);
  private readonly entries = inject(EntriesApi);
  private readonly catalog = inject(Catalog);
  private readonly notifier = inject(Notifier);
  private readonly document = inject(DOCUMENT);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly columns = COLUMNS;

  protected readonly file = signal<File | null>(null);
  protected readonly preview = signal<ImportResult | null>(null);
  protected readonly imported = signal<ImportResult | null>(null);
  protected readonly busy = signal(false);
  protected readonly failure = signal<string | null>(null);
  protected readonly dragging = signal(false);

  protected readonly step = computed(() => (this.imported() ? 3 : this.preview() ? 2 : 1));
  protected readonly counts = computed(() => {
    const result = this.imported() ?? this.preview();
    return result
      ? [
          { label: 'import.entries', value: result.entries },
          { label: 'nav.accounts', value: result.accounts },
          { label: 'nav.categories', value: result.categories },
          { label: 'import.recurrences', value: result.recurrences },
          { label: 'import.transfers', value: result.transfers },
        ]
      : [];
  });

  protected choose(files: FileList | null | undefined): void {
    const file = files?.[0];
    if (file) void this.analyse(file);
  }

  protected drop(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(false);
    this.choose(event.dataTransfer?.files);
  }

  protected async confirm(): Promise<void> {
    const file = this.file();
    if (!file) return;
    const result = await this.send(file, false);
    if (!result) return;
    this.imported.set(result);
    await this.catalog.reload();
    this.notifier.done('import.done', { count: result.entries });
  }

  protected startOver(): void {
    this.file.set(null);
    this.preview.set(null);
    this.imported.set(null);
    this.failure.set(null);
  }

  /** Everything in the workspace as one file: a backup, or the way out to a spreadsheet. */
  protected async exportAll(): Promise<void> {
    try {
      const blob = await this.entries.export({});
      const link = this.document.createElement('a');
      link.href = URL.createObjectURL(blob);
      link.download = `friendly-cash-flow-${today()}.csv`;
      link.click();
      URL.revokeObjectURL(link.href);
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  private async analyse(file: File): Promise<void> {
    this.startOver();
    this.file.set(file);
    this.preview.set(await this.send(file, true));
  }

  private async send(file: File, dryRun: boolean): Promise<ImportResult | null> {
    this.busy.set(true);
    this.failure.set(null);
    try {
      return await this.api.entries(file, dryRun);
    } catch (error) {
      this.failure.set(error instanceof ApiError && error.message ? error.message : null);
      if (!this.failure()) this.notifier.failed(error);
      return null;
    } finally {
      this.busy.set(false);
    }
  }
}
