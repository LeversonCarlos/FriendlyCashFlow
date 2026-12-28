import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import {
  AuditApi,
  AuditChange,
  AuditDetail,
  AuditRecord,
  AuditState,
  BudgetState,
  EntryState,
  RecurrenceState,
} from '../../core/api/audit.api';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { AuditWords } from './audit-words';

/** What a dialog that closes with this value asks of whoever opened it. */
export const UNDO_THIS = 'undo';

interface Row {
  field: string;
  before: string;
  after: string;
}

interface ChangeView extends AuditChange {
  rows: Row[];
}

/**
 * One audit record opened: every record it changed, with what each field was before and what
 * it became. Fields that stayed the same are left out; they are not what the person came for.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatDialogModule, TranslocoDirective, Icon, LoadState],
  styles: `
    .facts {
      display: grid;
      grid-template-columns: auto minmax(0, 1fr);
      gap: 4px 16px;
      margin: 0 0 14px;

      dt {
        color: var(--fcf-ink-soft);
      }

      dd {
        margin: 0;
        overflow-wrap: anywhere;
      }
    }
    .change {
      margin-top: 14px;
      border: 1px solid var(--fcf-line);
      border-radius: var(--fcf-radius-control);

      header {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: 8px;
        padding: 8px 12px;
      }

      &.undone .record {
        color: var(--fcf-ink-soft);
      }
    }
    .record {
      font-weight: 600;
    }
    // Every record lines its columns up with the ones above and below.
    table.data {
      table-layout: fixed;
    }
    table.data th:first-child,
    table.data td:first-child {
      width: 26%;
      color: var(--fcf-ink-soft);
    }
    td.before {
      color: var(--fcf-ink-soft);
    }
    td.after {
      font-weight: 500;
    }
    td {
      overflow-wrap: anywhere;
    }
    fcf-icon {
      vertical-align: -3px;
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <h2 mat-dialog-title>{{ words.action(record.action) }}</h2>

      <mat-dialog-content>
        <dl class="facts">
          <dt>{{ t('audit.when') }}</dt>
          <dd class="num">{{ fmt.timestamp(record.at) }}</dd>
          <dt>{{ t('audit.who') }}</dt>
          <dd>
            {{ record.actorName }}
            @if (record.actor === 'apiToken') {
              <span class="tag brand">{{ t('audit.token') }}</span>
            } @else if (record.actor === 'system') {
              <span class="tag">{{ t('audit.system') }}</span>
            }
          </dd>
          <dt>{{ t('audit.round') }}</dt>
          <dd>
            <code>{{ record.operationId }}</code>
            @if (record.operationNote) {
              {{ record.operationNote }}
            }
          </dd>
          @if (record.summary) {
            <dt>{{ t('audit.detail') }}</dt>
            <dd>{{ record.summary }}</dd>
          }
        </dl>

        <fcf-load-state [of]="detail" (retry)="load()" />

        @if (detail.value(); as loaded) {
          @if (loaded.changes.length === 0) {
            <p class="muted">{{ t('audit.nothingToCompare') }}</p>
          }
          @for (change of changes(); track change.id) {
            <section class="change" [class.undone]="change.undone">
              <header>
                <span class="record">
                  {{ t('audit.changeEntities.' + change.entity) }} {{ change.entityId }}
                </span>
                <span class="tag">{{ t('audit.kinds.' + change.kind) }}</span>
                @if (change.undone) {
                  <span class="tag warning">{{ t('audit.undoneState') }}</span>
                }
                @if (change.restoredAs) {
                  <span class="muted small">{{
                    t('audit.restoredAs', { id: change.restoredAs })
                  }}</span>
                }
              </header>
              <table class="data">
                <thead>
                  <tr>
                    <th>{{ t('audit.field') }}</th>
                    <th>{{ t('audit.before') }}</th>
                    <th>{{ t('audit.after') }}</th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of change.rows; track row.field) {
                    <tr>
                      <td>{{ t('audit.fields.' + row.field) }}</td>
                      <td class="before">{{ row.before }}</td>
                      <td class="after">{{ row.after }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </section>
          }
          @if (loaded.truncated) {
            <p class="muted small">{{ t('audit.detailTruncated') }}</p>
          }
        }
      </mat-dialog-content>

      <mat-dialog-actions>
        @if (record.undoable) {
          <button matButton="outlined" type="button" [mat-dialog-close]="undoThis">
            <fcf-icon name="undo" [size]="16" /> {{ t('audit.undoThis') }}
          </button>
        }
        <span class="spacer"></span>
        <button matButton type="button" mat-dialog-close>{{ t('common.close') }}</button>
      </mat-dialog-actions>
    </ng-container>
  `,
})
export class AuditDetailDialog {
  private readonly api = inject(AuditApi);
  private readonly catalog = inject(Catalog);
  private readonly i18n = inject(TranslocoService);
  protected readonly fmt = inject(Formatter);
  protected readonly words = inject(AuditWords);
  protected readonly record = inject<AuditRecord>(MAT_DIALOG_DATA);

  protected readonly undoThis = UNDO_THIS;
  protected readonly detail = new Loadable<AuditDetail>();
  protected readonly changes = computed<ChangeView[]>(() =>
    (this.detail.value()?.changes ?? []).map((change) => ({ ...change, rows: this.rows(change) })),
  );

  constructor() {
    this.load();
  }

  protected load(): void {
    void this.detail.load(() => this.api.record(this.record.id));
  }

  /** One row per field whose words differ between the two states. */
  private rows(change: AuditChange): Row[] {
    const before = this.readable(change.entity, change.before);
    const after = this.readable(change.entity, change.after);
    return Object.keys({ ...before, ...after })
      .map((field) => ({ field, before: before[field] ?? '', after: after[field] ?? '' }))
      .filter((row) => row.before !== row.after);
  }

  /** A state as the person would read it: names in place of ids, money and dates formatted. */
  private readable(entity: AuditChange['entity'], state?: AuditState): Record<string, string> {
    if (!state) return {};
    if (entity === 'budget') return { value: this.fmt.money((state as BudgetState).value) };
    if (entity === 'recurrence') {
      const series = state as RecurrenceState;
      return {
        account: this.account(series.accountId),
        value: this.fmt.money(series.value),
        count: String(series.count),
        initialDate: this.day(series.initialDate),
      };
    }
    const entry = state as EntryState;
    return {
      type: this.i18n.translate(
        entry.type === 2 ? 'entries.kinds.income' : 'entries.kinds.expense',
      ),
      text: entry.text,
      value: this.fmt.money(entry.value),
      dueDate: this.day(entry.dueDate),
      paid: this.i18n.translate(entry.paid ? 'audit.yes' : 'audit.no'),
      payDate: this.day(entry.payDate),
      account: this.account(entry.accountId),
      category: this.category(entry.categoryId),
    };
  }

  /** States carry a date-time; only its day matters here. */
  private day(value?: string): string {
    return value ? this.fmt.date(value.slice(0, 10)) : '';
  }

  /** The name, or the id when the account no longer exists. */
  private account(id?: number): string {
    return id ? (this.catalog.account(id)?.text ?? `#${id}`) : '';
  }

  private category(id?: number): string {
    return id ? (this.catalog.category(id)?.hierarchyText ?? `#${id}`) : '';
  }
}
