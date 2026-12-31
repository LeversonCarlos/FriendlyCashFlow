import { DestroyRef, Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { Entry, EntryType, IsoDate } from '../../core/api/models';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { suggestedDate } from './suggested-date';

export type EntryKind = EntryType | 'transfer';

export interface EntryContext {
  accountId?: number | null;
  range?: Pick<DateRange, 'from' | 'to'>;
}

export interface EntryDraft extends EntryContext {
  type: EntryType;
  entry?: Entry;
  date?: IsoDate;
}

export interface TransferDraft {
  transferId?: string | null;
  fromAccountId?: number | null;
  toAccountId?: number | null;
  value?: number | null;
  date?: IsoDate;
}

@Injectable({ providedIn: 'root' })
export class EntryEditor {
  private readonly dialog = inject(MatDialog);
  private readonly catalog = inject(Catalog);
  private context: (() => EntryContext) | null = null;

  startFrom(context: () => EntryContext): void {
    this.context = context;
    inject(DestroyRef).onDestroy(() => {
      if (this.context === context) this.context = null;
    });
  }

  create(kind: EntryKind, draft: Omit<EntryDraft, 'type' | 'entry'> = {}): Promise<boolean> {
    const start = { ...this.context?.(), ...draft };
    return kind === 'transfer'
      ? this.transfer({
          fromAccountId: start.accountId,
          date: start.date ?? suggestedDate(start.range, null),
        })
      : this.entry({ ...start, type: kind });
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

  private async open<D>(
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
