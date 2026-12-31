import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Params, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AccountsApi } from '../../core/api/ledger.api';
import { Account, AccountType } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Preferences } from '../../core/preferences';
import { ScreenActions } from '../../core/screen-actions';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { RowAction, RowActions } from '../../shared/row-actions';
import { SEARCH_PATH, searchParams } from '../entries/search-link';
import { AccountDialog, AccountDialogData } from './account-dialog';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';

/** Where the money is: bank accounts, wallets, cards and investments, with what each one holds. */
@Component({
  selector: 'fcf-accounts-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatTooltipModule, TranslocoDirective, Icon, RowActions],
  templateUrl: './accounts-page.html',
  styles: `
    @use 'styles/viewport';

    // What ends a line, in the heading of a group (a new account) and in each account (take it
    // away), has one width: the amounts before it share their right edge.
    .end {
      display: flex;
      flex: none;
      align-items: center;
      align-self: center;
      justify-content: flex-end;
      width: 76px;
      margin-block: -8px;

      .mat-mdc-button-base {
        flex: none;
        margin-right: -12px;
      }

      @include viewport.phone {
        width: 28px;
      }
    }
    fcf-row-actions.end {
      margin-right: -8px;
      padding-left: 8px;
      box-sizing: content-box;

      .mat-mdc-button-base {
        margin-right: 0;
      }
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
    .others {
      margin-left: -12px;
    }
  `,
})
export class AccountsPage {
  private readonly api = inject(AccountsApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly preferences = inject(Preferences);
  protected readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly search = SEARCH_PATH;
  protected readonly icons = ACCOUNT_ICON;
  protected readonly actions: RowAction<'delete'>[] = [
    { id: 'delete', icon: 'delete', label: 'common.delete', danger: true },
  ];

  constructor() {
    if (this.session.canEdit()) {
      inject(ScreenActions).offer([
        { icon: 'wallet', label: 'accounts.new', run: () => this.edit() },
      ]);
    }
  }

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
    (this.preferences.countInactive()
      ? this.catalog.accounts()
      : this.catalog.activeAccounts()
    ).reduce((sum, account) => sum + account.balance, 0),
  );

  /** Opens the form of an account, or of a new one, which starts as the kind of the group asked. */
  /** A click on the line. */
  /** Every entry the account ever had: what its count is of. */
  protected entriesOf(account: Account): Params {
    return searchParams({ accountIds: [account.id], period: 'everything' });
  }

  protected open(account: Account): void {
    if (this.session.canEdit()) this.edit(account);
  }

  protected edit(account?: Account, type?: AccountType): void {
    this.dialog
      .open<AccountDialog, AccountDialogData, boolean>(AccountDialog, {
        data: { account, type },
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
