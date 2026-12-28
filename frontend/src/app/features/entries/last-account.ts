import { Injectable, inject } from '@angular/core';
import { Catalog } from '../../core/ledger/catalog';

const STORAGE_KEY = 'fcf.lastAccount';

/**
 * The account a new entry starts with. Most of what a person records goes through the same
 * account, so the form opens on the one used last; before there is one, on the account that has
 * the most entries and is not a card. It is a starting point: the field stays in the form.
 */
@Injectable({ providedIn: 'root' })
export class LastAccount {
  private readonly catalog = inject(Catalog);

  suggest(): number | null {
    const remembered = this.catalog.account(this.read());
    if (remembered?.active) return remembered.id;

    const busiest = [...this.catalog.activeAccounts()].sort(
      (a, b) =>
        Number(a.type === 'creditCard') - Number(b.type === 'creditCard') ||
        b.entryCount - a.entryCount,
    );
    return busiest[0]?.id ?? null;
  }

  remember(accountId: number): void {
    try {
      localStorage.setItem(STORAGE_KEY, String(accountId));
    } catch {
      // Storage may be unavailable (private browsing); the form then opens on the first account.
    }
  }

  private read(): number {
    try {
      return Number(localStorage.getItem(STORAGE_KEY)) || 0;
    } catch {
      return 0;
    }
  }
}
