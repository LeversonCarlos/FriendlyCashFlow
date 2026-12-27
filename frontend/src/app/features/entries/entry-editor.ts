import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { Entry, IsoDate } from '../../core/api/models';
import { Catalog } from '../../core/ledger/catalog';

export type EntryKind = 'expense' | 'income' | 'transfer';

export interface EntryDraft {
  /** The entry being changed; absent for a new one. */
  entry?: Entry;
  kind?: EntryKind;
  date?: IsoDate;
  accountId?: number | null;
}

/** Opens the form where entries and transfers are created and changed, from anywhere in the application. */
@Injectable({ providedIn: 'root' })
export class EntryEditor {
  private readonly dialog = inject(MatDialog);
  private readonly catalog = inject(Catalog);

  create(draft: Omit<EntryDraft, 'entry'> = {}): Promise<boolean> {
    return this.open(draft);
  }

  edit(entry: Entry): Promise<boolean> {
    return this.open({ entry });
  }

  /** Resolves to true when something was saved or removed. Every screen is then told to refresh. */
  private async open(draft: EntryDraft): Promise<boolean> {
    // Loaded on demand: the form is not needed to draw the first screen.
    const { EntryDialog } = await import('./entry-dialog');
    const changed = await firstValueFrom(
      this.dialog
        .open<InstanceType<typeof EntryDialog>, EntryDraft, boolean>(EntryDialog, {
          data: draft,
          width: '560px',
        })
        .afterClosed(),
    );
    if (changed) this.catalog.ledgerChanged();
    return changed === true;
  }
}
