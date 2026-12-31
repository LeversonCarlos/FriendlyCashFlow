import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  inject,
  input,
  model,
  output,
} from '@angular/core';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuditActor, AuditRecord } from '../../core/api/audit.api';
import { Formatter } from '../../core/format/formatter';
import { Icon, IconName } from '../../shared/icon';
import { AuditWords } from './audit-words';

const NOTHING: ReadonlySet<number> = new Set();
const ICONS: Record<AuditActor, IconName> = { user: 'user', apiToken: 'key', system: 'settings' };

/** The first characters of a round id are enough to tell rounds apart on screen. */
export const shortRound = (operationId: string) =>
  operationId.length > 10 ? `${operationId.slice(0, 8)}…` : operationId;

/**
 * Audit records as lines: when, who, what. A record that can still be undone has a box to
 * tick (Shift takes the ones in between); clicking the line opens what it changed.
 */
@Component({
  selector: 'fcf-audit-records',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatTooltipModule, TranslocoDirective, Icon],
  styles: `
    @use 'styles/rule';

    :host {
      --outer: 26px minmax(0, 1fr) 132px;
      --inner: 128px minmax(160px, 0.5fr) minmax(150px, 0.6fr) minmax(0, 1fr);

      display: block;
    }
    :host(.with-round) {
      --outer: 26px minmax(0, 1fr) 92px 132px;
    }
    .head,
    .line {
      display: grid;
      grid-template-columns: var(--outer);
      align-items: center;
      column-gap: 12px;
      padding: 0 var(--fcf-gutter);
    }
    .cells {
      display: grid;
      grid-template-columns: var(--inner);
      align-items: center;
      column-gap: 12px;
      min-width: 0;
    }
    .head {
      @include rule.inset(100%);

      --rule: var(--fcf-line-strong);

      position: sticky;
      top: 0;
      z-index: 1;
      height: 32px;
      background-color: var(--fcf-surface);
      color: var(--fcf-ink-soft);
      font-size: 0.8rem;
      font-weight: 500;
    }
    .line {
      @include rule.inset(100%);

      --rule: var(--fcf-line);

      min-height: 38px;

      &:hover {
        background-color: var(--fcf-hover);
      }

      &.ticked {
        background-color: var(--fcf-brand-soft);
        box-shadow: inset 3px 0 0 var(--fcf-brand);
      }
    }
    button.cells {
      height: 100%;
      min-height: 38px;
      padding: 0;
      border: 0;
      background: none;
      color: inherit;
      font: inherit;
      text-align: left;
      cursor: pointer;

      &:focus-visible {
        outline: 2px solid var(--fcf-brand);
        outline-offset: -2px;
      }
    }
    .cells > span {
      min-width: 0;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .box {
      display: flex;
      align-items: center;
      justify-content: center;
    }
    .when,
    .summary {
      color: var(--fcf-ink-soft);
    }
    .summary span {
      margin-right: 14px;
    }
    .who fcf-icon {
      margin-right: 4px;
      color: var(--fcf-ink-faint);
    }
    .round {
      padding: 0;
      border: 0;
      background: none;
      color: var(--fcf-brand-strong);
      font-family: ui-monospace, 'Cascadia Mono', Consolas, monospace;
      font-size: 0.82rem;
      text-align: left;
      cursor: pointer;

      &:hover {
        text-decoration: underline;
      }
    }
    .state {
      display: flex;
      justify-content: flex-end;
      color: var(--fcf-ink-faint);
      font-size: 0.82rem;
      white-space: nowrap;
    }
    // What was already undone is history of the history: written lighter.
    .line.undone .action {
      color: var(--fcf-ink-soft);
      text-decoration: line-through;
    }

    @media (max-width: 899px) {
      :host,
      :host(.with-round) {
        --outer: 26px minmax(0, 1fr) auto;
        --inner: minmax(0, 1fr) minmax(0, 1fr);
      }
      .head,
      .round {
        display: none;
      }
      .line {
        padding: 6px var(--fcf-gutter);
      }
      .cells {
        row-gap: 2px;
      }
      .summary {
        grid-column: 1 / -1;
      }
    }
  `,
  host: { '[class.with-round]': 'showRound()' },
  template: `
    <div role="table" *transloco="let t">
      <div class="head" role="row">
        <span class="box" role="columnheader">
          @if (tickable().length > 0) {
            <input
              type="checkbox"
              [checked]="allTicked()"
              [indeterminate]="someTicked()"
              [attr.aria-label]="t('audit.tickAll')"
              (click)="tickAll()"
            />
          }
        </span>
        <span class="cells">
          <span role="columnheader">{{ t('audit.when') }}</span>
          <span role="columnheader">{{ t('audit.who') }}</span>
          <span role="columnheader">{{ t('audit.action') }}</span>
          <span role="columnheader">{{ t('audit.detail') }}</span>
        </span>
        @if (showRound()) {
          <span role="columnheader">{{ t('audit.round') }}</span>
        }
        <span role="columnheader"></span>
      </div>

      @for (record of records(); track record.id) {
        <div
          class="line"
          role="row"
          [class.ticked]="selection().has(record.id)"
          [class.undone]="record.isUndone"
        >
          <span class="box" role="cell">
            @if (record.undoable) {
              <input
                type="checkbox"
                [checked]="selection().has(record.id)"
                [attr.aria-label]="t('audit.tick', { action: words.action(record.action) })"
                (click)="tick(record, $event)"
              />
            }
          </span>
          <button type="button" class="cells" (click)="opened.emit(record)">
            <span class="when num" role="cell">{{ fmt.timestamp(record.at) }}</span>
            <span class="who" role="cell">
              <fcf-icon [name]="icons[record.actor]" [size]="15" />
              {{ record.actorName }}
            </span>
            <span class="action" role="cell">{{ words.action(record.action) }}</span>
            @let facts = words.facts(record.summary);
            <span class="summary" role="cell" [title]="facts.join(', ')">
              @for (fact of facts; track $index) {
                <span>{{ fact }}</span>
              }
            </span>
          </button>
          @if (showRound()) {
            <!-- Records written before rounds existed carry no round. -->
            <span role="cell">
              @if (record.operationId) {
                <button
                  type="button"
                  class="round"
                  [matTooltip]="t('audit.filterByRound')"
                  (click)="roundPicked.emit(record.operationId)"
                >
                  {{ short(record.operationId) }}
                </button>
              }
            </span>
          }
          <span class="state" role="cell">
            @if (record.isUndone) {
              <span class="tag">{{ t('audit.undoneState') }}</span>
            } @else if (record.undone > 0) {
              <span class="tag warning">{{ t('audit.partlyUndone') }}</span>
            } @else if (record.changes === 0) {
              {{ t('audit.notUndoable') }}
            }
          </span>
        </div>
      }
    </div>
  `,
})
export class AuditRecords {
  protected readonly fmt = inject(Formatter);
  protected readonly words = inject(AuditWords);

  readonly records = input.required<AuditRecord[]>();
  /** Ids of the ticked records. One set serves every list on screen. */
  readonly selection = model<ReadonlySet<number>>(NOTHING);
  /** Shows the round of each record; pointless inside a round that is already open. */
  readonly showRound = input(false, { transform: booleanAttribute });

  readonly opened = output<AuditRecord>();
  readonly roundPicked = output<string>();

  protected readonly short = shortRound;
  protected readonly icons = ICONS;
  protected readonly tickable = computed(() =>
    this.records()
      .filter((record) => record.undoable)
      .map((record) => record.id),
  );
  protected readonly allTicked = computed(
    () => this.tickable().length > 0 && this.tickable().every((id) => this.selection().has(id)),
  );
  protected readonly someTicked = computed(
    () => !this.allTicked() && this.tickable().some((id) => this.selection().has(id)),
  );

  private lastTicked: number | null = null;

  protected tick(record: AuditRecord, event: MouseEvent): void {
    const ids = this.tickable();
    const selection = new Set(this.selection());
    const ticking = !selection.has(record.id);

    const from = this.lastTicked === null ? -1 : ids.indexOf(this.lastTicked);
    const to = ids.indexOf(record.id);
    const range =
      event.shiftKey && from >= 0
        ? ids.slice(Math.min(from, to), Math.max(from, to) + 1)
        : [record.id];
    for (const id of range) {
      if (ticking) selection.add(id);
      else selection.delete(id);
    }

    this.lastTicked = record.id;
    this.selection.set(selection);
  }

  /** Only the records of this list: the ones ticked in another list stay as they are. */
  protected tickAll(): void {
    const selection = new Set(this.selection());
    const ticking = !this.allTicked();
    for (const id of this.tickable()) {
      if (ticking) selection.add(id);
      else selection.delete(id);
    }
    this.selection.set(selection);
  }
}
