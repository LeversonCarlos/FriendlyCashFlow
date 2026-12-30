import { describe, expect, it } from 'vitest';
import { nextInvoiceDue, suggestedDate, suggestedPayDate } from './suggested-date';

const NOW = '2026-12-29';
const month = (key: string, last: number) => ({ from: `${key}-01`, to: `${key}-${last}` });

describe('suggestedDate', () => {
  it('is today while the screen shows the current month, or no period at all', () => {
    expect(suggestedDate(null, null, NOW)).toBe(NOW);
    expect(suggestedDate(month('2026-12', 31), null, NOW)).toBe(NOW);
    // A longer period that has this month in it is still about now.
    expect(suggestedDate({ from: '2024-01-01', to: '2026-12-31' }, null, NOW)).toBe(NOW);
    expect(suggestedDate({ from: NOW, to: '2027-01-28' }, null, NOW)).toBe(NOW);
  });

  it('is the first day of a month to come and the last day of a month gone', () => {
    expect(suggestedDate(month('2027-03', 31), null, NOW)).toBe('2027-03-01');
    expect(suggestedDate(month('2026-10', 31), null, NOW)).toBe('2026-10-31');
    expect(suggestedDate(month('2026-02', 28), null, NOW)).toBe('2026-02-28');
    expect(suggestedDate({ from: '2025-01-01', to: '2025-12-31' }, null, NOW)).toBe('2025-12-31');
  });

  it('is the next invoice of a card while the screen shows now', () => {
    // Closes on the 28th, due on the 5th: the invoice of January closed yesterday.
    expect(suggestedDate(month('2026-12', 31), { dueDay: 5, closingDay: 28 }, NOW)).toBe(
      '2027-02-05',
    );
    // Closes on the 3rd, due on the 10th: what is bought today is due in January.
    expect(suggestedDate(null, { dueDay: 10, closingDay: 3 }, NOW)).toBe('2027-01-10');
  });

  it('is the invoice of the month in view for a card, when that is not the current one', () => {
    expect(suggestedDate(month('2026-10', 31), { dueDay: 20 }, NOW)).toBe('2026-10-20');
    expect(suggestedDate(month('2027-02', 28), { dueDay: 31 }, NOW)).toBe('2027-02-28');
  });
});

describe('nextInvoiceDue', () => {
  it('counts the closing day itself as still open', () => {
    expect(nextInvoiceDue({ dueDay: 10, closingDay: 3 }, '2026-12-03')).toBe('2026-12-10');
    expect(nextInvoiceDue({ dueDay: 10, closingDay: 3 }, '2026-12-04')).toBe('2027-01-10');
  });

  it('assumes ten days between closing and due when the card does not say', () => {
    expect(nextInvoiceDue({ dueDay: 20 }, '2026-12-10')).toBe('2026-12-20');
    expect(nextInvoiceDue({ dueDay: 20 }, '2026-12-11')).toBe('2027-01-20');
  });
});

describe('suggestedPayDate', () => {
  it('is the due date once that day is gone: the entry is being written down after the fact', () => {
    expect(suggestedPayDate('2026-12-25', NOW)).toBe('2026-12-25');
  });

  it('is today when the entry is settled on its day or ahead of it, as on an open invoice', () => {
    expect(suggestedPayDate(NOW, NOW)).toBe(NOW);
    expect(suggestedPayDate('2027-01-10', NOW)).toBe(NOW);
    expect(suggestedPayDate(null, NOW)).toBe(NOW);
  });
});
