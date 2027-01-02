import { Injectable, inject } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';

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
  'member-join',
  'member-role',
  'member-remove',
  'invite-create',
  'invite-remove',
  'token-create',
  'token-revoke',
  'workspace-create',
  'workspace-rename',
  'workspace-currency',
  'audit-undo',
]);

const slug = (action: string) => action.replace(/\./g, '-');

@Injectable({ providedIn: 'root' })
export class AuditWords {
  private readonly i18n = inject(TranslocoService);

  action(action: string): string {
    const key = slug(action);
    return KNOWN.has(key) ? this.i18n.translate('audit.actions.' + key) : action;
  }

  summary(actions: { action: string; count: number }[]): string {
    return actions.map(({ action, count }) => this.counted(action, count)).join(', ');
  }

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
