import { ParamMap, Params } from '@angular/router';
import { EntryType, IsoDate, NO_CATEGORY } from '../../core/api/models';
import { DateRange, RangePreset, rangeFromParams } from '../../core/format/ranges';

/**
 * The address of the search, written by the screens that send people there with a question
 * ("what is in this category?") and read by the search itself. Both sides are here, so that a
 * link and the screen it opens cannot come to speak of different things.
 */
export const SEARCH_PATH = '/search';

export type SearchStatus = 'all' | 'paid' | 'pending';
export type SearchKind = 'any' | EntryType | 'transfer';

/** What another screen asks the search to show. */
export interface SearchAsk {
  type?: EntryType;
  status?: 'paid' | 'pending';
  accountIds?: readonly number[];
  /** A category, with what is under it; null asks for what has no category. */
  categoryId?: number | null;
  /** Two days, or one of the periods the search knows by name. */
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
    ...(ask.period
      ? { period: ask.period }
      : ask.from && ask.to
        ? { from: ask.from, to: ask.to }
        : {}),
  };
}

/** What the search starts with, as its address says. */
export interface SearchStart {
  text: string;
  kind: SearchKind;
  status: SearchStatus;
  accountIds: number[];
  /** "Without a category" is one more thing to tick among the categories. */
  categoryIds: number[];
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
    range: rangeFromParams(params, usualPeriod),
  };
}
