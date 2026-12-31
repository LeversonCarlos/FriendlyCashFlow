import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import { IsoDate, Paged } from './models';

export type { Paged };

export type AuditActor = 'user' | 'apiToken' | 'system';
export type AuditActorFilter = 'person' | 'token' | 'system';

export interface AuditFilter {
  from?: IsoDate;
  to?: IsoDate;
  actor?: AuditActorFilter;
  tokenId?: number;
  operationId?: string;
  entity?: string;
  entityId?: string;
  undoable?: boolean;
}

export interface AuditRecord {
  id: number;
  at: string;
  actor: AuditActor;
  actorName: string;
  tokenId?: number;
  action: string;
  entityId?: string;
  summary?: string;
  operationId: string;
  operationNote?: string;
  changes: number;
  undone: number;
  undoable: boolean;
  isUndone: boolean;
  undoneAt?: string;
  undoneByOperationId?: string;
}

export interface EntryState {
  /** 1 expense, 2 income. */
  type: 1 | 2;
  accountId?: number;
  text: string;
  categoryId?: number;
  recurrencyId?: number;
  transferId?: string;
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
  entityId: number;
  kind: 'created' | 'updated' | 'removed';
  before?: AuditState;
  after?: AuditState;
  undone: boolean;
  restoredAs?: number;
}

export interface AuditDetail {
  record: AuditRecord;
  changes: AuditChange[];
  truncated: boolean;
}

export interface AuditOperation {
  operationId: string;
  note?: string;
  actor: AuditActor;
  actorName: string;
  tokenId?: number;
  firstAt: string;
  lastAt: string;
  records: number;
  changes: number;
  undoable: number;
  actions: { action: string; count: number }[];
}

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
  effect?: 'removed' | 'restored' | 'reverted';
  reason?: string;
}

export interface UndoResult {
  dryRun: boolean;
  operationId: string;
  records: number;
  changes: number;
  undone: number;
  conflicts: number;
  notUndoable: number;
  alreadyUndone: number;
  truncated: boolean;
  items: UndoItem[];
}

@Injectable({ providedIn: 'root' })
export class AuditApi {
  private readonly http = inject(HttpClient);

  records(filter: AuditFilter = {}, page = 1, pageSize = 50): Promise<Paged<AuditRecord>> {
    return firstValueFrom(
      this.http.get<Paged<AuditRecord>>(`${API}/workspace/audit`, {
        params: query({ ...filter, page, pageSize }),
      }),
    );
  }

  record(id: number): Promise<AuditDetail> {
    return firstValueFrom(this.http.get<AuditDetail>(`${API}/workspace/audit/${id}`));
  }

  operations(filter: AuditFilter = {}, page = 1, pageSize = 50): Promise<Paged<AuditOperation>> {
    const { from, to, actor, tokenId, undoable } = filter;
    return firstValueFrom(
      this.http.get<Paged<AuditOperation>>(`${API}/workspace/audit/operations`, {
        params: query({ from, to, actor, tokenId, undoable, page, pageSize }),
      }),
    );
  }

  undo(request: UndoRequest): Promise<UndoResult> {
    return firstValueFrom(this.http.post<UndoResult>(`${API}/workspace/audit/undo`, request));
  }
}
