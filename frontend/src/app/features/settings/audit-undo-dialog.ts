import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuditApi, UndoItem, UndoResult } from '../../core/api/audit.api';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Icon } from '../../shared/icon';
import { AuditWords } from './audit-words';

/** What to undo: the ticked audit records, or everything a round did. */
export interface UndoTarget {
  ids?: number[];
  operationId?: string;
}

const OUTCOMES: UndoItem['outcome'][] = ['undone', 'conflict', 'notUndoable'];

/**
 * Undoing starts with a rehearsal: the server is asked what would happen and the answer is
 * shown before anything is written. Only then does the button do it for real.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatDialogModule, MatProgressBarModule, TranslocoDirective, Icon],
  styles: `
    .counts {
      margin: 12px 0 4px;
      border-block: 1px solid var(--fcf-line);
    }
    h3 {
      display: flex;
      align-items: center;
      gap: 8px;
      margin: 16px 0 2px;
    }
    .list > li {
      padding-inline: 0;
      min-height: 40px;
    }
    .conflict h3,
    .conflict .sub {
      color: var(--fcf-warning-ink);
    }
  `,
  template: `
    <ng-container *transloco="let t">
      @let title = t(target.operationId ? 'audit.undoRoundTitle' : 'audit.undoRecordsTitle');
      <h2 mat-dialog-title>{{ title }}</h2>

      <mat-dialog-content>
        @if (preview(); as plan) {
          <p>{{ t('audit.undoRule') }}</p>

          <div class="figures counts">
            <div class="figure">
              <span class="label">{{ t('audit.willUndo') }}</span>
              <span class="value">{{ plan.undone }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('audit.conflicts') }}</span>
              <span class="value" [class.critical]="plan.conflicts > 0">{{ plan.conflicts }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('audit.cannotUndo') }}</span>
              <span class="value">{{ plan.notUndoable }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('audit.alreadyUndone') }}</span>
              <span class="value">{{ plan.alreadyUndone }}</span>
            </div>
          </div>

          @for (group of groups(); track group.outcome) {
            <section [class]="group.outcome">
              <h3>
                @if (group.outcome === 'conflict') {
                  <fcf-icon name="alert" [size]="18" />
                }
                {{ t('audit.outcomes.' + group.outcome) }}
              </h3>
              <ul class="list">
                @for (item of group.items; track $index) {
                  <li>
                    <div class="grow">
                      <div class="title meta">
                        @for (fact of words.facts(item.description); track $index) {
                          <span>{{ fact }}</span>
                        } @empty {
                          {{ words.action(item.action) }}
                        }
                      </div>
                      <div class="sub">
                        @if (item.reason) {
                          {{ item.reason }}
                        } @else if (item.effect) {
                          {{ t('audit.effects.' + item.effect) }}
                        }
                      </div>
                    </div>
                  </li>
                }
              </ul>
            </section>
          }

          @if (plan.truncated) {
            <p class="muted small">{{ t('audit.undoTruncated') }}</p>
          }
        } @else {
          <mat-progress-bar mode="indeterminate" [attr.aria-label]="t('common.loading')" />
        }
      </mat-dialog-content>

      <mat-dialog-actions>
        <span class="spacer"></span>
        <button matButton type="button" [mat-dialog-close]="false">
          {{ t('common.cancel') }}
        </button>
        <button
          matButton="filled"
          type="button"
          [disabled]="busy() || !preview()?.undone"
          (click)="confirm()"
        >
          <fcf-icon name="undo" [size]="16" />
          {{
            preview()?.undone === 1
              ? t('audit.undoConfirmOne')
              : t('audit.undoConfirm', { count: preview()?.undone ?? 0 })
          }}
        </button>
      </mat-dialog-actions>
    </ng-container>
  `,
})
export class AuditUndoDialog {
  private readonly reference = inject(MatDialogRef<AuditUndoDialog, boolean>);
  private readonly api = inject(AuditApi);
  private readonly notifier = inject(Notifier);
  private readonly catalog = inject(Catalog);
  protected readonly words = inject(AuditWords);
  protected readonly target = inject<UndoTarget>(MAT_DIALOG_DATA);

  /** What the server says would happen; nothing was written to get it. */
  protected readonly preview = signal<UndoResult | null>(null);
  protected readonly busy = signal(false);
  protected readonly groups = computed(() => {
    const items = this.preview()?.items ?? [];
    return OUTCOMES.map((outcome) => ({
      outcome,
      items: items.filter((item) => item.outcome === outcome),
    })).filter((group) => group.items.length > 0);
  });

  constructor() {
    void this.rehearse();
  }

  protected async confirm(): Promise<void> {
    this.busy.set(true);
    try {
      const result = await this.api.undo({ ...this.target, dryRun: false });
      this.notifier.done(result.undone === 1 ? 'audit.undoneOne' : 'audit.undone', {
        count: result.undone,
      });
      this.catalog.ledgerChanged();
      this.reference.close(true);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  /** A refusal (an API token, someone who is not the owner) closes the dialog with the reason. */
  private async rehearse(): Promise<void> {
    try {
      this.preview.set(await this.api.undo({ ...this.target, dryRun: true }));
    } catch (error) {
      this.notifier.failed(error);
      this.reference.close(false);
    }
  }
}
