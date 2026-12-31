import { ReconciledLine, StatementReconciliation } from '../../core/api/cards.api';
import { Entry } from '../../core/api/models';
import {
  changesOf,
  choicesOf,
  decided,
  decisionOf,
  rowsOf,
  sectionOf,
  standingOf,
} from './check-rows';

const entry = (id: number, text: string, value: number, extra: Partial<Entry> = {}) =>
  ({ id, text, value, type: 'expense', paid: true, categoryId: 1, ...extra }) as Entry;

const line = (index: number, description: string, amount: number) => ({
  index,
  line: { date: '2026-04-03', description, amount, kind: 'purchase' as const },
});

const check = (lines: Partial<ReconciledLine>[], missing: Entry[] = []) =>
  rowsOf({ lines, missing } as StatementReconciliation);

describe('rows of an invoice check', () => {
  it('spreads the lines over what changes, what is new, what leaves and what stays', () => {
    const rows = check(
      [
        { ...line(0, 'PADARIA', 20), status: 'matched', entry: entry(1, 'Padaria', 20) },
        {
          ...line(1, 'TELEFONICA', 90),
          status: 'matched',
          entry: entry(2, 'Celular', 80, { paid: false }),
          changes: { markPaid: true, value: 90 },
        },
        {
          ...line(2, 'LIVRARIA', 60),
          status: 'new',
          proposal: { text: 'Livros', value: 60, categoryId: 7 } as ReconciledLine['proposal'],
        },
        { ...line(3, 'PAGAMENTO', -500), status: 'ignored', reason: 'payment' },
      ],
      [entry(9, 'Pizza', 60)],
    );

    expect(rows.map((row) => [row.key, sectionOf(row)])).toEqual([
      ['line-0', 'same'],
      ['line-1', 'changed'],
      ['line-2', 'new'],
      ['entry-9', 'removed'],
    ]);
    expect([...changesOf(rows[1])]).toEqual(['value', 'paid']);
    expect(changesOf(rows[2]).size).toBe(4);

    const said = { statementDate: '2026-04-03' };
    expect(rows.map(decisionOf)).toEqual([
      { action: 'ignore', entryId: 1, statementText: 'PADARIA', ...said },
      {
        action: 'update',
        entryId: 2,
        statementText: 'TELEFONICA',
        ...said,
        value: 90,
        paid: true,
      },
      {
        action: 'create',
        statementText: 'LIVRARIA',
        ...said,
        type: 'expense',
        text: 'Livros',
        value: 60,
        categoryId: 7,
        paid: true,
      },
      { action: 'remove', entryId: 9 },
    ]);
  });

  it('sends a row to nothing changes when what was suggested is turned down', () => {
    const rows = check(
      [
        {
          ...line(0, 'TELEFONICA', 90),
          status: 'matched',
          entry: entry(2, 'Celular', 90, { paid: false }),
        },
        { ...line(1, 'LIVRARIA', 60), status: 'new' },
      ],
      [entry(9, 'Pizza', 60)],
    );
    expect(decisionOf(rows[0])).toMatchObject({ action: 'settle', entryId: 2 });

    const [phone, books, pizza] = rows;
    let next = decided(rows, phone, phone.entry, standingOf(phone.entry!));
    next = decided(next, books, null, null);
    next = decided(next, pizza, pizza.entry, standingOf(pizza.entry!));

    expect(next.map(sectionOf)).toEqual(['same', 'same', 'same']);
    // The line left out and the entry kept outside the statement say nothing to the API.
    expect(next.map(decisionOf).map((decision) => decision?.action ?? null)).toEqual([
      'ignore',
      null,
      null,
    ]);
  });

  it('sets apart the lines of another card, which are only recorded here when the person says so', () => {
    const lineOf = (index: number, description: string, amount: number) => {
      const item = line(index, description, amount);
      return { ...item, line: { ...item.line, card: '2222' } };
    };
    const owner = { accountId: 5, accountText: 'Cartão azul' };
    const rows = check([
      {
        ...lineOf(0, 'MUSICA', 22),
        status: 'elsewhere',
        owner,
        entry: entry(8, 'Música', 22),
      },
      { ...lineOf(1, 'JOGOS', 30), status: 'elsewhere', owner },
    ]);

    expect(rows.map((row) => [sectionOf(row), row.entry, row.owner?.recorded])).toEqual([
      ['elsewhere', null, true],
      ['elsewhere', null, false],
    ]);
    expect(rows.map(decisionOf)).toEqual([
      { action: 'ignore', card: '2222' },
      { action: 'ignore', card: '2222' },
    ]);

    const [, games] = decided(rows, rows[1], null, rows[1].suggested);
    expect(sectionOf(games)).toBe('new');
    expect(decisionOf(games)).toMatchObject({ action: 'create', text: 'JOGOS', card: '2222' });
  });

  it('takes the category away with a zero and says when the entry is still open', () => {
    const [row] = check([
      { ...line(0, 'PADARIA', 20), status: 'matched', entry: entry(1, 'Padaria', 20) },
    ]);
    const [next] = decided([row], row, row.entry, {
      ...standingOf(row.entry!),
      categoryId: null,
      paid: false,
    });

    expect(decisionOf(next)).toMatchObject({ action: 'update', categoryId: 0, paid: false });
  });

  it('gives a doubtful line the likeliest entry, and swaps it when the person says it is another', () => {
    const [gift, pharmacy] = [entry(1, 'Presente', 42), entry(2, 'Farmácia', 42)];
    const candidates = [gift, pharmacy].map((candidate) => ({ entry: candidate, similarity: 0 }));
    const rows = check([{ ...line(0, 'EC *XPTO', 42), status: 'ambiguous', candidates }]);

    expect(rows.map((row) => [row.entry?.id, sectionOf(row)])).toEqual([
      [1, 'same'],
      [2, 'removed'],
    ]);
    expect(choicesOf(rows[0], rows)).toEqual([gift, pharmacy]);

    const swapped = decided(rows, rows[0], pharmacy, standingOf(pharmacy));
    expect(swapped.map((row) => [row.key, row.entry?.id, sectionOf(row)])).toEqual([
      ['line-0', 2, 'same'],
      ['entry-1', 1, 'removed'],
    ]);

    // None of them: the line becomes a new entry, and both are out of the statement.
    const none = decided(swapped, swapped[0], null, swapped[0].suggested);
    expect(none.map((row) => sectionOf(row))).toEqual(['new', 'removed', 'removed']);
  });

  it('does not offer a doubtful line an entry that another line already took', () => {
    const [first, second, third] = [
      entry(1, 'Uber', 25),
      entry(2, 'Táxi', 25),
      entry(3, 'Ônibus', 25),
    ];
    const candidates = [first, second, third].map((candidate) => ({
      entry: candidate,
      similarity: 0,
    }));
    const rows = check([
      { ...line(0, 'XPTO', 25), status: 'ambiguous', candidates },
      { ...line(1, 'XPTO', 25), status: 'ambiguous', candidates },
    ]);

    expect(rows.map((row) => row.entry?.id)).toEqual([1, 2, 3]);
    expect(choicesOf(rows[0], rows)).toEqual([first, third]);
  });
});
