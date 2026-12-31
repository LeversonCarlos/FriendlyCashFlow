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
import { ChangeGroup, ReadChange, groupChanges } from './audit-change-groups';
import { LoadState } from '../../shared/load-state';
import { AuditWords } from './audit-words';

/** What a dialog that closes with this value asks of whoever opened it. */
export const UNDO_THIS = 'undo';

interface Row {
  field: string;
  before: string;
  after: string;
}

/** On a phone the columns have no heading above them: these fields carry their name. */
const NAMED = new Set(['dueDate', 'paid', 'payDate', 'count', 'initialDate']);
const FIGURES = new Set(['dueDate', 'payDate', 'count', 'initialDate']);

/**
 * One audit record opened: every record it changed, with what each field was before and what
 * it became. One record alone has its fields down the page; several of a kind take a line each,
 * with what they share said once above them. Fields that stayed the same are left out.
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
    .change .facts {
      margin: 0;
      padding: 0 12px 10px;
    }
    // Every record lines its columns up with the ones above and below.
    table.fields {
      table-layout: fixed;
    }
    table.fields th:first-child,
    table.fields td:first-child {
      width: 26%;
      color: var(--fcf-ink-soft);
    }
    td.before,
    s {
      color: var(--fcf-ink-soft);
    }
    s {
      margin-right: 6px;
    }
    td.after {
      font-weight: 500;
    }
    td {
      overflow-wrap: anywhere;
    }
    table.lines {
      // Collapsed borders are drawn cell by cell and, on a half pixel, one column ends up a
      // pixel below its neighbours.
      border-collapse: separate;
      border-spacing: 0;

      th.id,
      td.id {
        width: 1%;
        color: var(--fcf-ink-soft);
        white-space: nowrap;
      }
      td.lead {
        font-weight: 500;
      }
      td.num {
        white-space: nowrap;
        overflow-wrap: normal;
      }
      tr.undone td {
        color: var(--fcf-ink-soft);
      }
    }
    // No room for columns: each record is a short block, its name and its figure on the first
    // line as on every list, the rest under them.
    @media (max-width: 599px) {
      table.lines {
        display: block;

        thead {
          display: none;
        }
        tbody {
          display: block;
        }
        tr {
          display: grid;
          grid-template-columns: minmax(0, 1fr) auto;
          gap: 2px 12px;
          padding: 9px 12px;
          border-top: 1px solid var(--fcf-line);
        }
        td {
          grid-column: 1;
          padding: 0;
          border: 0;
          color: var(--fcf-ink-soft);
          font-size: 0.86rem;
        }
        td[data-label]::before {
          content: attr(data-label) ' ';
        }
        td.lead {
          grid-row: 1;
          color: var(--fcf-ink);
          font-size: inherit;
        }
        td.figure {
          grid-column: 2;
          grid-row: 1;
          color: var(--fcf-ink);
          font-size: inherit;
        }
        td.id {
          grid-column: 2;
          grid-row: 2;
          width: auto;
          text-align: right;
        }
        td.state {
          grid-column: 1 / -1;
        }
      }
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
            <dd class="meta">
              @for (fact of words.facts(record.summary); track $index) {
                <span>{{ fact }}</span>
              }
            </dd>
          }
        </dl>

        <fcf-load-state [of]="detail" (retry)="load()" />

        @if (detail.value(); as loaded) {
          @if (loaded.changes.length === 0) {
            <p class="muted">{{ t('audit.nothingToCompare') }}</p>
          }
          @for (group of groups(); track group.entity + group.kind) {
            @if (group.lines.length > 1) {
              <section class="change">
                <header>
                  <span class="record">{{
                    t('audit.groups.' + group.entity + '.' + group.kind)
                  }}</span>
                </header>
                @if (group.shared.length > 0) {
                  <dl class="facts">
                    @for (cell of group.shared; track cell.field) {
                      <dt>{{ t('audit.fields.' + cell.field) }}</dt>
                      <dd>
                        @if (cell.before) {
                          <s>{{ cell.before }}</s>
                        }
                        {{ cell.value }}
                      </dd>
                    }
                  </dl>
                }
                <table class="data lines">
                  <thead>
                    <tr>
                      <th class="id">{{ t('audit.number') }}</th>
                      @for (field of group.columns; track field) {
                        <th [class.end]="field === 'value'">{{ t('audit.fields.' + field) }}</th>
                      }
                      @if (group.marked) {
                        <th></th>
                      }
                    </tr>
                  </thead>
                  <tbody>
                    @for (line of group.lines; track line.change.id) {
                      <tr [class.undone]="line.change.undone">
                        <td class="id num" [attr.data-label]="t('audit.number')">
                          {{ line.change.entityId }}
                        </td>
                        @for (cell of line.cells; track cell.field; let first = $first) {
                          <td
                            [class]="look(cell.field, first)"
                            [attr.data-label]="
                              named(cell.field) ? t('audit.fields.' + cell.field) : null
                            "
                          >
                            @if (cell.before) {
                              <s>{{ cell.before }}</s>
                            }
                            {{ cell.value }}
                          </td>
                        }
                        @if (group.marked) {
                          <td class="state">
                            @if (line.change.undone) {
                              <span class="tag warning">{{ t('audit.undoneState') }}</span>
                            }
                            @if (line.change.restoredAs) {
                              <span class="muted small">{{
                                t('audit.restoredAs', { id: line.change.restoredAs })
                              }}</span>
                            }
                          </td>
                        }
                      </tr>
                    }
                  </tbody>
                </table>
              </section>
            }
          }
          @for (change of alone(); track change.id) {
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
              <table class="data fields">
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
  private readonly read = computed<ReadChange[]>(() =>
    (this.detail.value()?.changes ?? []).map((change) => ({
      id: change.id,
      entity: change.entity,
      entityId: change.entityId,
      kind: change.kind,
      undone: change.undone,
      restoredAs: change.restoredAs,
      before: this.readable(change.entity, change.before),
      after: this.readable(change.entity, change.after),
    })),
  );
  protected readonly groups = computed<ChangeGroup[]>(() => groupChanges(this.read()));
  /** The records that are the only one of their kind in this change: fields down the page. */
  protected readonly alone = computed(() =>
    this.groups()
      .filter((group) => group.lines.length === 1)
      .map((group) => ({ ...group.lines[0].change, rows: this.rows(group.lines[0].change) })),
  );

  constructor() {
    this.load();
  }

  protected load(): void {
    void this.detail.load(() => this.api.record(this.record.id));
  }

  protected named(field: string): boolean {
    return NAMED.has(field);
  }

  /** How a cell is set: the first names the record, the figure closes the line. */
  protected look(field: string, first: boolean): string {
    if (field === 'value') return 'end num figure';
    return [first ? 'lead' : '', FIGURES.has(field) ? 'num' : ''].join(' ').trim();
  }

  /** One row per field whose words differ between the two states. */
  private rows(change: ReadChange): Row[] {
    return Object.keys({ ...change.before, ...change.after })
      .map((field) => ({
        field,
        before: change.before[field] ?? '',
        after: change.after[field] ?? '',
      }))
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
