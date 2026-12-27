import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { YearMonth } from '../format/dates';
import { API, query } from './ledger.api';
import {
  CashflowReport,
  CategoryReport,
  Commitments,
  Dashboard,
  EntryType,
  IsoDate,
  NetWorthReport,
} from './models';

@Injectable({ providedIn: 'root' })
export class InsightsApi {
  private readonly http = inject(HttpClient);

  dashboard({ year, month }: YearMonth): Promise<Dashboard> {
    return firstValueFrom(
      this.http.get<Dashboard>(`${API}/dashboard`, { params: query({ year, month }) }),
    );
  }

  cashflow(from: IsoDate, to: IsoDate): Promise<CashflowReport> {
    return firstValueFrom(
      this.http.get<CashflowReport>(`${API}/reports/cashflow`, { params: query({ from, to }) }),
    );
  }

  categories(
    from: IsoDate,
    to: IsoDate,
    type: EntryType,
    parentId?: number | null,
  ): Promise<CategoryReport> {
    return firstValueFrom(
      this.http.get<CategoryReport>(`${API}/reports/categories`, {
        params: query({ from, to, type, parentId }),
      }),
    );
  }

  netWorth(from: IsoDate, to: IsoDate): Promise<NetWorthReport> {
    return firstValueFrom(
      this.http.get<NetWorthReport>(`${API}/reports/net-worth`, { params: query({ from, to }) }),
    );
  }

  commitments(months = 12): Promise<Commitments> {
    return firstValueFrom(
      this.http.get<Commitments>(`${API}/reports/commitments`, { params: query({ months }) }),
    );
  }
}
