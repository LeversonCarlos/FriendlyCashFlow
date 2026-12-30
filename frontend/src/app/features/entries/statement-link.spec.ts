import { convertToParamMap } from '@angular/router';
import { NO_CATEGORY } from '../../core/api/models';
import { customRange, presetRange } from '../../core/format/ranges';
import { StatementAsk, readStatement, statementParams } from './statement-link';

/** The address as the router hands it to the statement: what is null is not in it. */
const arrive = (ask: StatementAsk) =>
  readStatement(
    convertToParamMap(
      Object.fromEntries(
        Object.entries(statementParams(ask))
          .filter(([, value]) => value !== null)
          .map(([key, value]) => [key, `${value}`]),
      ),
    ),
  );

describe('link to the statement', () => {
  it('opens the statement on the period, the account and the category another screen asked for', () => {
    const start = arrive({
      range: customRange('2026-11-01', '2026-11-30'),
      accountIds: [25],
      categoryIds: [42],
    });

    expect([start.range.from, start.range.to]).toEqual(['2026-11-01', '2026-11-30']);
    expect(start.accountIds).toEqual([25]);
    expect(start.categoryIds).toEqual([42]);
  });

  it('keeps a period that is not a whole month, and what has no category', () => {
    const start = arrive({
      range: customRange('2026-01-10', '2026-03-05'),
      categoryIds: [NO_CATEGORY, 7],
    });

    expect([start.range.from, start.range.to]).toEqual(['2026-01-10', '2026-03-05']);
    expect(start.accountIds).toEqual([]);
    expect(start.categoryIds).toEqual([NO_CATEGORY, 7]);
  });

  it('leaves out of the address what was not asked', () => {
    expect(statementParams({ range: presetRange('thisYear') })).toEqual({
      period: 'thisYear',
      m: null,
      from: null,
      to: null,
      accounts: null,
      categories: null,
    });
  });

  it('ignores what an address has that is not an id', () => {
    const start = readStatement(convertToParamMap({ accounts: '0,x,25', categories: '-1,0,3' }));

    expect(start.accountIds).toEqual([25]);
    expect(start.categoryIds).toEqual([0, 3]);
  });
});
