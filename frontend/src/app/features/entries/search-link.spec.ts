import { convertToParamMap } from '@angular/router';
import { NO_CATEGORY } from '../../core/api/models';
import { SearchAsk, readSearch, searchParams } from './search-link';

/** The address as the router hands it to the search: every value a string. */
const arrive = (ask: SearchAsk) =>
  readSearch(
    convertToParamMap(
      Object.fromEntries(
        Object.entries(searchParams(ask)).map(([key, value]) => [
          key,
          Array.isArray(value) ? value.map(String) : `${value}`,
        ]),
      ),
    ),
    'last12',
  );

describe('link to the search', () => {
  it('opens the search on the category, the kind and the days another screen asked for', () => {
    const start = arrive({ type: 'expense', categoryId: 42, from: '2026-11-01', to: '2026-11-30' });

    expect(start.kind).toBe('expense');
    expect(start.categoryIds).toEqual([42]);
    expect([start.range.from, start.range.to]).toEqual(['2026-11-01', '2026-11-30']);
    expect(start.status).toBe('all');
  });

  it('opens on one description, whatever its words are part of', () => {
    const start = arrive({ type: 'expense', texts: ['Despesas do Mês'], categoryId: 42 });

    expect(start.texts).toEqual(['Despesas do Mês']);
    expect(start.categoryIds).toEqual([42]);
    expect(start.text).toBe('');
  });

  it('asks for what has no category as one more category', () => {
    expect(arrive({ categoryId: null }).categoryIds).toEqual([NO_CATEGORY]);
  });

  it('opens on what is pending over every period', () => {
    const start = arrive({ status: 'pending', period: 'everything' });

    expect(start.status).toBe('pending');
    expect(start.range.preset).toBe('everything');
  });

  it('opens on what the accounts of a statement still had open before it', () => {
    const start = arrive({
      status: 'pending',
      accountIds: [7, 9],
      from: '1990-01-01',
      to: '2026-11-30',
    });

    expect(start.status).toBe('pending');
    expect(start.accountIds).toEqual([7, 9]);
    expect(start.range.to).toBe('2026-11-30');
  });

  it('starts from the usual period and no filter when nothing was asked', () => {
    const start = arrive({});

    expect(start).toMatchObject({
      text: '',
      kind: 'any',
      status: 'all',
      accountIds: [],
      categoryIds: [],
    });
    expect(start.range.preset).toBe('last12');
  });
});
