import { ParamMap, Params } from '@angular/router';
import { NO_CATEGORY } from '../../core/api/models';
import { DateRange, rangeFromParams, rangeParams } from '../../core/format/ranges';

export const STATEMENT_PATH = '/entries';

export interface StatementAsk {
  range: DateRange;
  accountIds?: readonly number[];
  categoryIds?: readonly number[];
}

export function statementParams(ask: StatementAsk): Params {
  return {
    ...rangeParams(ask.range),
    accounts: ask.accountIds?.join(',') || null,
    categories: ask.categoryIds?.join(',') || null,
  };
}

export function readStatement(params: ParamMap): Required<StatementAsk> {
  const numbers = (name: string, least: number) =>
    (params.get(name) ?? '')
      .split(',')
      .filter((part) => part !== '')
      .map(Number)
      .filter((id) => Number.isInteger(id) && id >= least);
  return {
    range: rangeFromParams(params),
    accountIds: numbers('accounts', 1),
    categoryIds: numbers('categories', NO_CATEGORY),
  };
}
