import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AccountsApi } from '../../core/api/ledger.api';
import { Account } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { AccountDialog } from './account-dialog';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';

/** Where the money is: bank accounts, wallets, cards and investments, with what each one holds. */
@Component({
  selector: 'fcf-accounts-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatCheckboxModule,
    MatTooltipModule,
    TranslocoDirective,
    Icon,
  ],
  templateUrl: './accounts-page.html',
  styles: `
    fcf-icon {
      vertical-align: -3px;
    }
    .group {
      margin-bottom: 16px;
    }
    .type-icon {
      color: var(--fcf-ink-soft);
    }
    .inactive .title {
      color: var(--fcf-ink-soft);
    }
    .amounts {
      display: flex;
      flex-direction: column;
      align-items: flex-end;
      line-height: 1.3;
    }
    .list a.title {
      color: inherit;
      text-decoration: none;
    }
    .list a.title:hover {
      text-decoration: underline;
    }
    .total {
      font-family: var(--fcf-font-display);
      font-weight: 600;
    }
  `,
})
export class AccountsPage {
  private readonly api = inject(AccountsApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  protected readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly icons = ACCOUNT_ICON;

  protected readonly showInactive = signal(false);
  protected readonly hasInactive = computed(() =>
    this.catalog.accounts().some((account) => !account.active),
  );

  protected readonly groups = computed(() => {
    const visible = this.catalog
      .accounts()
      .filter((account) => account.active || this.showInactive());
    return ACCOUNT_TYPES.map((type) => {
      const accounts = visible.filter((account) => account.type === type);
      return {
        type,
        accounts,
        balance: accounts.reduce((sum, account) => sum + account.balance, 0),
      };
    }).filter((group) => group.accounts.length > 0);
  });
  protected readonly total = computed(() =>
    this.catalog.activeAccounts().reduce((sum, account) => sum + account.balance, 0),
  );

  protected edit(account?: Account): void {
    this.dialog
      .open<AccountDialog, Account | undefined, boolean>(AccountDialog, {
        data: account,
        width: '480px',
      })
      .afterClosed()
      .subscribe((saved) => saved && void this.catalog.reloadAccounts());
  }

  protected async remove(account: Account): Promise<void> {
    if (!(await this.confirm.ask('accounts.confirmDelete', { name: account.text }))) return;
    try {
      await this.api.remove(account.id);
      await this.catalog.reloadAccounts();
      this.notifier.done('accounts.deleted');
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
