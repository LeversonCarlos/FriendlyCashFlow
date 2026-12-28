import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { EntriesApi } from '../../core/api/ledger.api';
import { Entry, EntryType, IsoDate } from '../../core/api/models';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';

export type EntryKind = EntryType | 'transfer';

export interface EntryDraft {
  type: EntryType;
  /** The entry being changed; absent for a new one. */
  entry?: Entry;
  date?: IsoDate;
  accountId?: number | null;
}

export interface TransferDraft {
  /** The transfer being changed; absent for a new one. */
  transferId?: string | null;
  fromAccountId?: number | null;
  toAccountId?: number | null;
  value?: number | null;
  date?: IsoDate;
}

/**
 * Opens the form that fits what is being recorded, from anywhere in the application: one for
 * an expense or an income, another for money that only moves between two accounts. It also
 * settles an entry straight from the line that shows it.
 */
@Injectable({ providedIn: 'root' })
export class EntryEditor {
  private readonly dialog = inject(MatDialog);
  private readonly catalog = inject(Catalog);
  private readonly api = inject(EntriesApi);
  private readonly notifier = inject(Notifier);

  /**
   * Settles an open entry, or takes the payment of a settled one back. A settled entry moves to
   * the day it was paid and leaves the lists of what is open, so the switch that did it is no
   * longer under the hand: the message that says what happened offers to revert it.
   */
  async settle(entry: Entry): Promise<void> {
    try {
      await this.setPaid(entry.id, !entry.paid);
      const done = entry.paid
        ? 'entries.markedPendingNamed'
        : entry.type === 'income'
          ? 'entries.markedReceivedNamed'
          : 'entries.markedPaidNamed';
      if (await this.notifier.undoable(done, { text: entry.text })) {
        await this.setPaid(entry.id, entry.paid);
      }
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  private async setPaid(id: number, paid: boolean): Promise<void> {
    if (paid) await this.api.pay(id);
    else await this.api.unpay(id);
    this.catalog.ledgerChanged();
  }

  create(kind: EntryKind, draft: Omit<EntryDraft, 'type' | 'entry'> = {}): Promise<boolean> {
    return kind === 'transfer'
      ? this.transfer({ fromAccountId: draft.accountId, date: draft.date })
      : this.entry({ ...draft, type: kind });
  }

  edit(entry: Entry): Promise<boolean> {
    return entry.transferId
      ? this.transfer({ transferId: entry.transferId })
      : this.entry({ type: entry.type, entry });
  }

  transfer(draft: TransferDraft): Promise<boolean> {
    return this.open(
      () => import('./transfer-dialog').then((module) => module.TransferDialog),
      draft,
      '480px',
    );
  }

  private entry(draft: EntryDraft): Promise<boolean> {
    return this.open(
      () => import('./entry-dialog').then((module) => module.EntryDialog),
      draft,
      '560px',
    );
  }

  /** Resolves to true when something was saved or removed. Every screen is then told to refresh. */
  private async open<D>(
    // Loaded on demand: the forms are not needed to draw the first screen.
    load: () => Promise<new (...args: never[]) => unknown>,
    data: D,
    width: string,
  ): Promise<boolean> {
    const component = await load();
    const changed = await firstValueFrom(
      this.dialog.open<unknown, D, boolean>(component, { data, width }).afterClosed(),
    );
    if (changed) this.catalog.ledgerChanged();
    return changed === true;
  }
}
