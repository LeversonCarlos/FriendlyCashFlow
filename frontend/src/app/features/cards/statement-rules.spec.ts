import { StatementLine } from '../../core/api/cards.api';
import { ruleFor } from './statement-rules';
import { WEEK } from './week-days';

const line = (date: string, amount: number): StatementLine => ({
  date,
  amount,
  description: 'DOCEIRA',
  kind: 'purchase',
});

describe('rule in use for a line of the statement', () => {
  const rules = [
    { maxValue: 55.27, days: [...WEEK], text: 'Pãezinhos' },
    { minValue: 55.28, maxValue: null, days: [1, 2, 3, 4, 5], text: 'Almoço' },
    { minValue: 55.28, days: [6, 0], text: 'Jantar' },
  ];

  it('is the one for its value and its day, limits included', () => {
    // 13 November 2026 is a Friday; the 14th, a Saturday.
    expect(ruleFor(rules, line('2026-11-13', 55.27))).toBe(0);
    expect(ruleFor(rules, line('2026-11-13', 55.28))).toBe(1);
    expect(ruleFor(rules, line('2026-11-14', 108.85))).toBe(2);
    // A refund is measured by its size.
    expect(ruleFor(rules, line('2026-11-14', -108.85))).toBe(2);
  });

  it('is none when no rule is for that day', () => {
    expect(ruleFor(rules.slice(1, 2), line('2026-11-14', 108.85))).toBe(-1);
  });
});
