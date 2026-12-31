import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  Account,
  AccountInput,
  Budget,
  BulkChanges,
  BulkResult,
  Category,
  CategoryInput,
  Entry,
  EntryFacets,
  EntryFilter,
  EntryInput,
  EntrySearchResult,
  EntrySort,
  EntryType,
  IsoDate,
  MonthFlow,
  PatternSuggestion,
  EndedRecurrences,
  FixedBillSuggestion,
  Recurrence,
  SeriesScope,
  Transfer,
  TransferInput,
} from './models';

export const API = '/api/v1';

export function query(values: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '') continue;
    if (Array.isArray(value)) value.forEach((item) => (params = params.append(key, item)));
    else params = params.set(key, value);
  }
  return params;
}

@Injectable({ providedIn: 'root' })
export class AccountsApi {
  private readonly http = inject(HttpClient);

  list(includeInactive = true): Promise<Account[]> {
    return firstValueFrom(
      this.http.get<Account[]>(`${API}/accounts`, { params: query({ includeInactive }) }),
    );
  }

  create(input: AccountInput): Promise<Account> {
    return firstValueFrom(this.http.post<Account>(`${API}/accounts`, input));
  }

  update(id: number, input: AccountInput): Promise<Account> {
    return firstValueFrom(this.http.put<Account>(`${API}/accounts/${id}`, input));
  }

  remove(id: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/accounts/${id}`));
  }
}

@Injectable({ providedIn: 'root' })
export class CategoriesApi {
  private readonly http = inject(HttpClient);

  list(): Promise<Category[]> {
    return firstValueFrom(this.http.get<Category[]>(`${API}/categories`));
  }

  create(input: CategoryInput): Promise<Category> {
    return firstValueFrom(this.http.post<Category>(`${API}/categories`, input));
  }

  update(id: number, input: CategoryInput): Promise<Category> {
    return firstValueFrom(this.http.put<Category>(`${API}/categories/${id}`, input));
  }

  remove(id: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/categories/${id}`));
  }
}

@Injectable({ providedIn: 'root' })
export class EntriesApi {
  private readonly http = inject(HttpClient);

  period(from: IsoDate, to: IsoDate, accountIds: number[] = []): Promise<MonthFlow> {
    return firstValueFrom(
      this.http.get<MonthFlow>(`${API}/entries/period`, {
        params: query({ from, to, accountIds }),
      }),
    );
  }

  search(
    filter: EntryFilter,
    page = 1,
    pageSize = 100,
    sort: EntrySort = '-date',
  ): Promise<EntrySearchResult> {
    return firstValueFrom(
      this.http.get<EntrySearchResult>(`${API}/entries`, {
        params: query({ ...filter, page, pageSize, sort }),
      }),
    );
  }

  facets(filter: EntryFilter): Promise<EntryFacets> {
    return firstValueFrom(
      this.http.get<EntryFacets>(`${API}/entries/facets`, { params: query(filter) }),
    );
  }

  export(filter: EntryFilter): Promise<Blob> {
    return firstValueFrom(
      this.http.get(`${API}/entries/export`, { params: query(filter), responseType: 'blob' }),
    );
  }

  create(input: EntryInput): Promise<Entry> {
    return firstValueFrom(this.http.post<Entry>(`${API}/entries`, input));
  }

  update(id: number, input: EntryInput, scope: SeriesScope = 'single'): Promise<Entry> {
    return firstValueFrom(
      this.http.put<Entry>(`${API}/entries/${id}`, input, { params: query({ scope }) }),
    );
  }

  remove(id: number, scope: SeriesScope = 'single'): Promise<void> {
    return firstValueFrom(
      this.http.delete<void>(`${API}/entries/${id}`, { params: query({ scope }) }),
    );
  }

  bulkUpdate(ids: number[], changes: BulkChanges): Promise<BulkResult> {
    return firstValueFrom(
      this.http.post<BulkResult>(`${API}/entries/bulk-update`, { ids, changes }),
    );
  }

  bulkDelete(ids: number[]): Promise<BulkResult> {
    return firstValueFrom(this.http.post<BulkResult>(`${API}/entries/bulk-delete`, { ids }));
  }

  suggestions(type: EntryType, text: string, limit = 8): Promise<PatternSuggestion[]> {
    return firstValueFrom(
      this.http.get<PatternSuggestion[]>(`${API}/patterns`, {
        params: query({ type, text, limit }),
      }),
    );
  }
}

@Injectable({ providedIn: 'root' })
export class TransfersApi {
  private readonly http = inject(HttpClient);

  get(id: string): Promise<Transfer> {
    return firstValueFrom(this.http.get<Transfer>(`${API}/transfers/${id}`));
  }

  create(input: TransferInput): Promise<Transfer> {
    return firstValueFrom(this.http.post<Transfer>(`${API}/transfers`, input));
  }

  update(id: string, input: TransferInput): Promise<Transfer> {
    return firstValueFrom(this.http.put<Transfer>(`${API}/transfers/${id}`, input));
  }

  remove(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/transfers/${id}`));
  }
}

@Injectable({ providedIn: 'root' })
export class RecurrencesApi {
  private readonly http = inject(HttpClient);

  list(activeOnly = true): Promise<Recurrence[]> {
    return firstValueFrom(
      this.http.get<Recurrence[]>(`${API}/recurrences`, { params: query({ activeOnly }) }),
    );
  }

  ended(skip: number, take: number, text = ''): Promise<EndedRecurrences> {
    return firstValueFrom(
      this.http.get<EndedRecurrences>(`${API}/recurrences/ended`, {
        params: query({ skip, take, text: text || undefined }),
      }),
    );
  }

  suggestions(): Promise<FixedBillSuggestion[]> {
    return firstValueFrom(this.http.get<FixedBillSuggestion[]>(`${API}/recurrences/suggestions`));
  }

  makeFixed(patternId: number): Promise<void> {
    return firstValueFrom(
      this.http.post<void>(`${API}/recurrences/suggestions/${patternId}`, null),
    );
  }

  end(id: number): Promise<void> {
    return firstValueFrom(this.http.post<void>(`${API}/recurrences/${id}/end`, null));
  }

  change(
    id: number,
    change: {
      count?: number;
      value?: number;
      categoryId?: number;
      accountId?: number;
      text?: string;
      dueDate?: IsoDate;
    },
  ): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${API}/recurrences/${id}`, change));
  }
}

@Injectable({ providedIn: 'root' })
export class BudgetsApi {
  private readonly http = inject(HttpClient);

  period(from: IsoDate, to: IsoDate): Promise<Budget> {
    return firstValueFrom(
      this.http.get<Budget>(`${API}/budgets/period`, { params: query({ from, to }) }),
    );
  }

  set(categoryId: number, value: number | null): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${API}/budgets/${categoryId}`, { value }));
  }
}
