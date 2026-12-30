import { ParamMap, Params } from '@angular/router';
import { NO_CATEGORY } from '../../core/api/models';
import { DateRange, rangeFromParams, rangeParams } from '../../core/format/ranges';

/**
 * The address of the statement, written by the screens that send people to it ("the entries of
 * this category in this period"), by the statement itself as its filters change, and read by it.
 * All of it is here, so that a link and the screen it opens cannot come to speak of different
 * things.
 */
export const STATEMENT_PATH = '/entries';

/** What the statement is of: a period, and the accounts and categories it is narrowed to. */
export interface StatementAsk {
  range: DateRange;
  accountIds?: readonly number[];
  /** A category answers for what is under it; `NO_CATEGORY` is what has none. */
  categoryIds?: readonly number[];
}

/** What is not asked is written as null, which takes it out of the address. */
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
