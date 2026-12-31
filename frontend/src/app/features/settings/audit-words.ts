import { Injectable, inject } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';

/**
 * The actions the dictionary has words for, written with a dash where the API writes a dot
 * ("entry-create" for `entry.create`). An action that is not here is shown as the API names it,
 * so a new one on the server never leaves a blank on screen.
 */
const KNOWN = new Set([
  'entry-create',
  'entry-batch-create',
  'entry-update',
  'entry-update-series',
  'entry-delete',
  'entry-delete-series',
  'entry-pay',
  'entry-unpay',
  'entry-bulk-update',
  'entry-bulk-delete',
  'transfer-create',
  'transfer-update',
  'transfer-delete',
  'invoice-pay',
  'statement-apply',
  'statement-rules',
  'import-csv',
  'budget-set',
  'recurrence-end',
  'recurrence-count',
  'recurrence-type',
  'account-create',
  'account-update',
  'account-delete',
  'category-create',
  'category-update',
  'category-delete',
  'member-add',
  'member-role',
  'member-remove',
  'token-create',
  'token-revoke',
  'workspace-create',
  'workspace-rename',
  'workspace-currency',
  'audit-undo',
]);

const slug = (action: string) => action.replace(/\./g, '-');

/** Says in the language of the person what the audit trail records with technical names. */
@Injectable({ providedIn: 'root' })
export class AuditWords {
  private readonly i18n = inject(TranslocoService);

  /** "Lançamento criado" for `entry.create`. */
  action(action: string): string {
    const key = slug(action);
    return KNOWN.has(key) ? this.i18n.translate('audit.actions.' + key) : action;
  }

  /** What a round did, shortest first to say: "12 lançamentos criados, 3 lançamentos pagos". */
  summary(actions: { action: string; count: number }[]): string {
    return actions.map(({ action, count }) => this.counted(action, count)).join(', ');
  }

  /** The facts of a record, which are recorded in one line, one by one. */
  facts(line: string | undefined): string[] {
    return line?.split(' · ') ?? [];
  }

  private counted(action: string, count: number): string {
    if (count === 1) return this.action(action);
    const key = slug(action);
    return KNOWN.has(key)
      ? this.i18n.translate('audit.counted.' + key, { count })
      : `${count} × ${action}`;
  }
}
