import { YearMonth } from '../../core/format/dates';
import { customRange, presetRange } from '../../core/format/ranges';
import { amountIn, canGroup, groupingOf, medianIn, slotsOf } from './grouping';

const DECEMBER = { year: 2026, month: 12 };
/** Every month from January 2024 to December 2026. */
const MONTHS: YearMonth[] = Array.from({ length: 36 }, (_, index) => ({
  year: 2024 + Math.floor(index / 12),
  month: (index % 12) + 1,
}));
const ALL = { from: '2024-01-01', to: '2026-12-01' };

describe('grouping of a report', () => {
  it('is offered past a year, and starts by year where the months would be too many to read', () => {
    expect(canGroup(presetRange('last12', DECEMBER))).toBe(false);
    expect(groupingOf(presetRange('last12', DECEMBER), 'year')).toBe('month');
    expect(canGroup(customRange('2025-11-10', '2026-11-20'))).toBe(true);
    expect(groupingOf(presetRange('last2Years', DECEMBER), null)).toBe('month');
    expect(groupingOf(presetRange('last5Years', DECEMBER), null)).toBe('year');
    expect(groupingOf(presetRange('last5Years', DECEMBER), 'monthOfYear')).toBe('monthOfYear');
  });

  it('adds up a year and averages a month of the year', () => {
    // 100 every month, and 700 in the January of 2025.
    const values = MONTHS.map(({ year, month }) => (year === 2025 && month === 1 ? 700 : 100));

    const years = slotsOf(MONTHS, 'year', ALL);
    expect(years.map((slot) => [slot.year, amountIn(slot, values, 'year')])).toEqual([
      [2024, 1200],
      [2025, 1800],
      [2026, 1200],
    ]);

    const [january, february] = slotsOf(MONTHS, 'monthOfYear', ALL);
    expect([january.month, amountIn(january, values, 'monthOfYear')]).toEqual([1, 300]);
    expect(medianIn(january, values)).toBe(100);
    expect(amountIn(february, values, 'monthOfYear')).toBe(100);
  });

  it('leaves out of an average the months before the first entry and the ones still to come', () => {
    const values = MONTHS.map(({ year }) => (year === 2024 ? 0 : 100));
    const slots = slotsOf(MONTHS, 'monthOfYear', { from: '2025-03-01', to: '2026-06-01' });

    // January happened once in the stretch, March twice; every month of the year is there, in order.
    expect(slots.map((slot) => slot.month)).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
    expect([slots[0].at.length, slots[2].at.length]).toEqual([1, 2]);
    expect(slots.every((slot) => amountIn(slot, values, 'monthOfYear') === 100)).toBe(true);
  });

  it('keeps the months one by one when that is what is asked', () => {
    const slots = slotsOf(MONTHS, 'month', ALL);
    expect(slots).toHaveLength(36);
    expect(slots[13]).toMatchObject({ year: 2025, month: 2, at: [13] });
  });
});
