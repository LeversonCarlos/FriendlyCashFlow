import { Injectable, inject } from '@angular/core';
import { Catalog } from '../../core/ledger/catalog';

const STORAGE_KEY = 'fcf.lastAccount';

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
      // Private browsing may refuse storage.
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
