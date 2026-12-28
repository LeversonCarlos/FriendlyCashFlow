import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import { IsoDate, Paged } from './models';

export type { Paged };

export type AuditActor = 'user' | 'apiToken' | 'system';
/** How the trail is filtered by who did it; not the same words the records carry. */
export type AuditActorFilter = 'person' | 'token' | 'system';

export interface AuditFilter {
  from?: IsoDate;
  to?: IsoDate;
  actor?: AuditActorFilter;
  tokenId?: number;
  /** Every call that carried the same `X-Operation-Id` header: one round of work. */
  operationId?: string;
  /** First part of the action: `entry`, `transfer`, `statement`… */
  entity?: string;
  /** Everything that touched one record, such as an entry id. */
  entityId?: string;
  undoable?: boolean;
}

export interface AuditRecord {
  id: number;
  /** UTC. */
  at: string;
  actor: AuditActor;
  /** The name of the person, or of the token when an agent did it. */
  actorName: string;
  tokenId?: number;
  /** What was done, as the API names it: entry.create, entry.bulk-update, statement.apply… */
  action: string;
  entityId?: string;
  summary?: string;
  operationId: string;
  operationNote?: string;
  /** Records changed in a way that can be reverted; 0 means there is nothing to undo. */
  changes: number;
  /** How many of those were already reverted. */
  undone: number;
  undoable: boolean;
  isUndone: boolean;
  undoneAt?: string;
  undoneByOperationId?: string;
}

export interface EntryState {
  /** 1 expense, 2 income: the stored value. */
  type: 1 | 2;
  accountId?: number;
  text: string;
  categoryId?: number;
  recurrencyId?: number;
  transferId?: string;
  /** ISO date-time. */
  dueDate: string;
  value: number;
  paid: boolean;
  payDate?: string;
}

export interface RecurrenceState {
  patternId: number;
  accountId: number;
  value: number;
  type: number;
  count: number;
  initialDate: string;
}

export interface BudgetState {
  value: number;
}

export type AuditState = EntryState | RecurrenceState | BudgetState;

export interface AuditChange {
  id: number;
  entity: 'entry' | 'recurrence' | 'budget';
  /** For a budget, the id of its category. */
  entityId: number;
  kind: 'created' | 'updated' | 'removed';
  /** Absent when the record was created. */
  before?: AuditState;
  /** Absent when the record was removed. */
  after?: AuditState;
  undone: boolean;
  /** The new id of a removed record that an undo brought back. */
  restoredAs?: number;
}

export interface AuditDetail {
  record: AuditRecord;
  /** The first 500 when `truncated`. */
  changes: AuditChange[];
  truncated: boolean;
}

export interface AuditOperation {
  operationId: string;
  note?: string;
  /** Who made the first record of the round. */
  actor: AuditActor;
  actorName: string;
  tokenId?: number;
  firstAt: string;
  lastAt: string;
  records: number;
  changes: number;
  /** Changes that can still be reverted. */
  undoable: number;
  actions: { action: string; count: number }[];
}

/** Audit records by id, a whole round, or both; `dryRun` answers without writing anything. */
export interface UndoRequest {
  ids?: number[];
  operationId?: string;
  dryRun?: boolean;
}

export interface UndoItem {
  auditId: number;
  action: string;
  entity?: 'entry' | 'recurrence' | 'budget';
  entityId?: number;
  description?: string;
  outcome: 'undone' | 'conflict' | 'notUndoable';
  /** What the undo does to the record. */
  effect?: 'removed' | 'restored' | 'reverted';
  /** Why it is a conflict or cannot be undone, in the language of the person. */
  reason?: string;
}

export interface UndoResult {
  dryRun: boolean;
  /** The round the undo itself was recorded under. */
  operationId: string;
  records: number;
  changes: number;
  undone: number;
  conflicts: number;
  notUndoable: number;
  alreadyUndone: number;
  /** `items` was cut at 500 of each kind; the counters are complete. */
  truncated: boolean;
  items: UndoItem[];
}

/** The audit trail of the workspace and the way back from it. Owners only. */
@Injectable({ providedIn: 'root' })
export class AuditApi {
  private readonly http = inject(HttpClient);

  /** Newest first. */
  records(filter: AuditFilter = {}, page = 1, pageSize = 50): Promise<Paged<AuditRecord>> {
    return firstValueFrom(
      this.http.get<Paged<AuditRecord>>(`${API}/workspace/audit`, {
        params: query({ ...filter, page, pageSize }),
      }),
    );
  }

  /** One record with the before and after of everything it changed. */
  record(id: number): Promise<AuditDetail> {
    return firstValueFrom(this.http.get<AuditDetail>(`${API}/workspace/audit/${id}`));
  }

  /** The rounds of work of a period, newest first. They cannot be filtered by kind of record. */
  operations(filter: AuditFilter = {}, page = 1, pageSize = 50): Promise<Paged<AuditOperation>> {
    const { from, to, actor, tokenId, undoable } = filter;
    return firstValueFrom(
      this.http.get<Paged<AuditOperation>>(`${API}/workspace/audit/operations`, {
        params: query({ from, to, actor, tokenId, undoable, page, pageSize }),
      }),
    );
  }

  /** Needs a person signed in with a password: an API token is refused. */
  undo(request: UndoRequest): Promise<UndoResult> {
    return firstValueFrom(this.http.post<UndoResult>(`${API}/workspace/audit/undo`, request));
  }
}
