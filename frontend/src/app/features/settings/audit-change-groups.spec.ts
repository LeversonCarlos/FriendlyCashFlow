import { describe, expect, it } from 'vitest';
import { ReadChange, groupChanges } from './audit-change-groups';

const entry = (text: string, value: string, more: Record<string, string> = {}) => ({
  type: 'Despesa',
  text,
  value,
  dueDate: '21/11/2026',
  paid: 'Sim',
  payDate: '21/11/2026',
  account: 'Cartão',
  category: 'Mercado',
  ...more,
});

const created = (id: number, text: string, value: string): ReadChange => ({
  id,
  entity: 'entry',
  entityId: 100 + id,
  kind: 'created',
  undone: false,
  before: {},
  after: entry(text, value),
});

const paid = (id: number, text: string, value: string): ReadChange => ({
  id,
  entity: 'entry',
  entityId: 100 + id,
  kind: 'updated',
  undone: false,
  before: entry(text, value, { paid: 'Não', payDate: '' }),
  after: entry(text, value),
});

describe('groupChanges', () => {
  it('lines the created records up by what differs and says once what they share', () => {
    const [group, ...rest] = groupChanges([
      created(1, 'Pães', 'R$ 10,00'),
      created(2, 'Feira', 'R$ 20,00'),
    ]);

    expect(rest).toEqual([]);
    expect(group.columns).toEqual(['text', 'value']);
    expect(group.shared.map((x) => x.field)).toEqual([
      'category',
      'account',
      'type',
      'dueDate',
      'paid',
      'payDate',
    ]);
    expect(group.lines[1].cells).toEqual([
      { field: 'text', before: '', value: 'Feira', changed: false },
      { field: 'value', before: '', value: 'R$ 20,00', changed: false },
    ]);
  });

  it('keeps what was created apart from what was changed', () => {
    const groups = groupChanges([created(1, 'Pães', 'R$ 10,00'), paid(2, 'Feira', 'R$ 20,00')]);

    expect(groups.map((x) => x.kind)).toEqual(['created', 'updated']);
  });

  it('shows on a changed line only what names the record and what the change touched', () => {
    const [group] = groupChanges([paid(1, 'Pães', 'R$ 10,00'), paid(2, 'Feira', 'R$ 20,00')]);

    expect(group.columns).toEqual(['text', 'value']);
    // Every line was paid the same way: said once, with what it replaced.
    expect(group.shared).toEqual([
      { field: 'paid', before: 'Não', value: 'Sim', changed: true },
      { field: 'payDate', before: '', value: '21/11/2026', changed: true },
    ]);
  });

  it('gives a change of its own a column when the lines changed differently', () => {
    const renamed: ReadChange = { ...paid(2, 'Feira', 'R$ 20,00') };
    renamed.before = entry('Lanche', 'R$ 20,00');

    const [group] = groupChanges([paid(1, 'Pães', 'R$ 10,00'), renamed]);

    // The date of payment ends the same on both lines, and only the first one got it now.
    expect(group.columns).toEqual(['text', 'paid', 'payDate', 'value']);
    expect(group.lines[1].cells[0]).toMatchObject({ before: 'Lanche', value: 'Feira' });
    expect(group.lines[1].cells[1]).toMatchObject({ before: '', value: 'Sim', changed: false });
  });

  it('shows a removed record as it was', () => {
    const gone: ReadChange = { ...created(1, 'Pães', 'R$ 10,00'), kind: 'removed' };
    gone.before = gone.after;
    gone.after = {};

    const [group] = groupChanges([gone]);

    expect(group.shared).toEqual([]);
    expect(group.lines[0].cells.find((x) => x.field === 'text')).toMatchObject({
      before: '',
      value: 'Pães',
    });
  });

  it('knows when a line was undone', () => {
    const [group] = groupChanges([
      created(1, 'Pães', 'R$ 10,00'),
      { ...created(2, 'Feira', 'R$ 20,00'), undone: true },
    ]);

    expect(group.marked).toBe(true);
  });
});
