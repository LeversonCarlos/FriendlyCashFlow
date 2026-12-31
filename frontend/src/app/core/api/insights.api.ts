import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import {
  BudgetReport,
  CashflowReport,
  CategoryReport,
  CategoryReportLine,
  Commitments,
  Dashboard,
  EntryType,
  IsoDate,
  NetWorthReport,
  YieldReport,
} from './models';

@Injectable({ providedIn: 'root' })
export class InsightsApi {
  private readonly http = inject(HttpClient);

  /** The home screen is always about now: the current month, and the thirty days ahead. */
  dashboard(): Promise<Dashboard> {
    return firstValueFrom(this.http.get<Dashboard>(`${API}/dashboard`));
  }

  budget(from: IsoDate, to: IsoDate): Promise<BudgetReport> {
    return firstValueFrom(
      this.http.get<BudgetReport>(`${API}/reports/budget`, { params: query({ from, to }) }),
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
    by: CategoryReportLine = 'category',
  ): Promise<CategoryReport> {
    return firstValueFrom(
      this.http.get<CategoryReport>(`${API}/reports/categories`, {
        params: query({ from, to, type, parentId, by }),
      }),
    );
  }

  netWorth(from: IsoDate, to: IsoDate): Promise<NetWorthReport> {
    return firstValueFrom(
      this.http.get<NetWorthReport>(`${API}/reports/net-worth`, { params: query({ from, to }) }),
    );
  }

  commitments(from: IsoDate, to: IsoDate): Promise<Commitments> {
    return firstValueFrom(
      this.http.get<Commitments>(`${API}/reports/commitments`, { params: query({ from, to }) }),
    );
  }

  yield(from: IsoDate, to: IsoDate): Promise<YieldReport> {
    return firstValueFrom(
      this.http.get<YieldReport>(`${API}/reports/yield`, { params: query({ from, to }) }),
    );
  }
}
