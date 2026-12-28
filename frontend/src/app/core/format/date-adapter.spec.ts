import { parseTypedDate } from './date-adapter';
import { toIso } from './dates';

const TODAY = new Date(2026, 11, 27);
const typed = (text: string, dayFirst = true) => {
  const date = parseTypedDate(text, dayFirst, TODAY);
  return date ? toIso(date) : null;
};

describe('dates as people type them', () => {
  it.each([
    ['05/12/2026', '2026-12-05'],
    ['5/12/26', '2026-12-05'],
    ['5-12-2026', '2026-12-05'],
    ['5.12.2026', '2026-12-05'],
    ['5 12 2026', '2026-12-05'],
    ['05122026', '2026-12-05'],
    ['051226', '2026-12-05'],
  ])('reads "%s" day first', (text, expected) => {
    expect(typed(text)).toBe(expected);
  });

  it('fills in what was left out with today', () => {
    expect(typed('5')).toBe('2026-12-05');
    expect(typed('5/3')).toBe('2026-03-05');
    expect(typed('0503')).toBe('2026-03-05');
  });

  it('reads the month first in en-US', () => {
    expect(typed('12/05/2026', false)).toBe('2026-12-05');
    expect(typed('3/5', false)).toBe('2026-03-05');
    // With the day alone there is no order to tell apart.
    expect(typed('5', false)).toBe('2026-12-05');
  });

  it('takes a two-digit year as the nearest century', () => {
    expect(typed('1/1/01')).toBe('2001-01-01');
    expect(typed('1/1/69')).toBe('2069-01-01');
    expect(typed('1/1/70')).toBe('1970-01-01');
  });

  it.each(['31/02/2026', '32/01/2026', '10/13/2026', 'amanhã', '1/2/3/4', '1/1/1800', '', '  '])(
    'refuses "%s"',
    (text) => {
      expect(typed(text)).toBeNull();
    },
  );

  it('accepts the 29th of February only in a leap year', () => {
    expect(typed('29/02/2028')).toBe('2028-02-29');
    expect(typed('29/02/2026')).toBeNull();
  });
});
