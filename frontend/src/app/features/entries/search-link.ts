import { ParamMap, Params } from '@angular/router';
import { EntryState, EntryType, IsoDate, NO_CATEGORY } from '../../core/api/models';
import { DateRange, RangePreset, rangeFromParams } from '../../core/format/ranges';

export const SEARCH_PATH = '/search';

export type SearchStatus = EntryState;
export type SearchKind = 'any' | EntryType | 'transfer';

export interface SearchAsk {
  type?: EntryType;
  status?: 'paid' | 'pending';
  accountIds?: readonly number[];
  categoryId?: number | null;
  texts?: readonly string[];
  from?: IsoDate;
  to?: IsoDate;
  period?: RangePreset;
}

export function searchParams(ask: SearchAsk): Params {
  return {
    ...(ask.type ? { type: ask.type } : {}),
    ...(ask.status ? { status: ask.status } : {}),
    ...(ask.accountIds?.length ? { account: [...ask.accountIds] } : {}),
    ...(ask.categoryId === undefined
      ? {}
      : ask.categoryId
        ? { category: ask.categoryId }
        : { uncategorized: true }),
    ...(ask.texts?.length ? { description: [...ask.texts] } : {}),
    ...(ask.period
      ? { period: ask.period }
      : ask.from && ask.to
        ? { from: ask.from, to: ask.to }
        : {}),
  };
}

export interface SearchStart {
  text: string;
  kind: SearchKind;
  status: SearchStatus;
  accountIds: number[];
  categoryIds: number[];
  texts: string[];
  range: DateRange;
}

export function readSearch(params: ParamMap, usualPeriod: RangePreset): SearchStart {
  const numbers = (name: string) => params.getAll(name).map(Number).filter(Boolean);
  return {
    text: params.get('text') ?? '',
    kind: (params.get('type') as SearchKind | null) ?? 'any',
    status: (params.get('status') as SearchStatus | null) ?? 'all',
    accountIds: numbers('account'),
    categoryIds: params.get('uncategorized') === 'true' ? [NO_CATEGORY] : numbers('category'),
    texts: params.getAll('description'),
    range: rangeFromParams(params, usualPeriod),
  };
}
