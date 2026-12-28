import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { YearMonth } from '../format/dates';
import { API, query } from './ledger.api';
import { EntryType, IsoDate } from './models';

/** Totals of a year, as recorded and in the money of `reference` when the price index is known. */
export interface YearTotals {
  year: number;
  /** Months of the period that fall in this year: fewer than 12 at the edges. */
  months: number;
  income: number;
  expense: number;
  net: number;
  savingsRate?: number;
  /** Inflation accumulated in those months: 0.0483 is 4.83%. */
  inflation?: number;
  real?: { income: number; expense: number; net: number };
}

/** The price index of the workspace's currency and the last month it was published for. */
export interface IndexReference extends YearMonth {
  /** The short name of the index: IPCA, CPI-U. */
  index: string;
}

export interface YearsReport {
  /** False when the currency of the workspace has no price index, or it could not be obtained. */
  indexAvailable: boolean;
  reference?: IndexReference;
  years: YearTotals[];
}

export interface CategoryYear {
  year: number;
  amount: number;
  real?: number;
  shareOfIncome?: number;
  shareOfExpense?: number;
}

export interface CategoryShareReport {
  type: EntryType;
  parentId?: number;
  parentText?: string;
  indexAvailable: boolean;
  reference?: IndexReference;
  years: { year: number; income: number; expense: number }[];
  categories: {
    categoryId?: number;
    text: string;
    hasChildren: boolean;
    total: number;
    years: CategoryYear[];
  }[];
}

export interface PeriodTotals {
  from: IsoDate;
  to: IsoDate;
  months: number;
  income: number;
  expense: number;
  net: number;
  savingsRate?: number;
}

export interface ComparedCategory {
  categoryId?: number;
  text: string;
  type: EntryType;
  hasChildren: boolean;
  a: number;
  b: number;
  delta: number;
  deltaPercent?: number;
  aMonthly: number;
  bMonthly: number;
}

export interface PeriodComparison {
  a: PeriodTotals;
  b: PeriodTotals;
  categories: ComparedCategory[];
}

export interface SeasonalityReport {
  years: number;
  months: {
    month: number;
    samples: number;
    medianIncome: number;
    medianExpense: number;
    averageIncome: number;
    averageExpense: number;
    minExpense: number;
    maxExpense: number;
  }[];
}

export interface RecurringItem {
  type: EntryType;
  text: string;
  categoryId?: number;
  categoryText?: string;
  monthsPresent: number;
  monthlyAverage: number;
  total: number;
  lastValue: number;
  lastDate: IsoDate;
}

export interface RecurringReport {
  from: IsoDate;
  to: IsoDate;
  months: number;
  minMonths: number;
  monthlyExpense: number;
  monthlyIncome: number;
  items: RecurringItem[];
}

export interface YieldReport {
  /** False when the currency of the workspace has no reference rate, or it could not be obtained. */
  indexAvailable: boolean;
  /** The short name of that reference rate: CDI, T-Bills. */
  index?: string;
  accounts: { id: number; text: string }[];
  years: {
    year: number;
    months: number;
    yield: number;
    averageBalance: number;
    rate?: number;
    /** The reference rate accumulated in the same months. */
    reference?: number;
    percentOfReference?: number;
  }[];
}

/** The reports that look across years: what changed, in what proportion and against what yardstick. */
@Injectable({ providedIn: 'root' })
export class ReportsApi {
  private readonly http = inject(HttpClient);

  years(from: IsoDate, to: IsoDate): Promise<YearsReport> {
    return this.get('years', { from, to });
  }

  categoryShare(
    from: IsoDate,
    to: IsoDate,
    type: EntryType,
    categoryId?: number | null,
  ): Promise<CategoryShareReport> {
    return this.get('category-share', { from, to, type, categoryId });
  }

  compare(
    a: { from: IsoDate; to: IsoDate },
    b: { from: IsoDate; to: IsoDate },
    categoryId?: number | null,
  ): Promise<PeriodComparison> {
    return this.get('compare', {
      'a.from': a.from,
      'a.to': a.to,
      'b.from': b.from,
      'b.to': b.to,
      categoryId,
    });
  }

  seasonality(from: IsoDate, to: IsoDate): Promise<SeasonalityReport> {
    return this.get('seasonality', { from, to });
  }

  recurring(months = 12, minMonths = 10): Promise<RecurringReport> {
    return this.get('recurring', { months, minMonths });
  }

  yield(from: IsoDate, to: IsoDate): Promise<YieldReport> {
    return this.get('yield', { from, to });
  }

  private get<T>(report: string, params: object): Promise<T> {
    return firstValueFrom(this.http.get<T>(`${API}/reports/${report}`, { params: query(params) }));
  }
}
