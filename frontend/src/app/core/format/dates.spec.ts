import {
  addMonths,
  firstDay,
  fromIso,
  lastDay,
  monthKey,
  monthOf,
  parseMonthKey,
  sameMonth,
  toIso,
} from './dates';

describe('dates', () => {
  it('keeps the calendar day when going to text and back, whatever the time zone', () => {
    expect(toIso(fromIso('2026-03-01'))).toBe('2026-03-01');
    expect(fromIso('2026-12-31').getDate()).toBe(31);
    expect(fromIso('2026-03-08T00:00:00').getMonth()).toBe(2);
  });

  it('walks across years in both directions', () => {
    expect(addMonths({ year: 2026, month: 11 }, 3)).toEqual({ year: 2027, month: 2 });
    expect(addMonths({ year: 2026, month: 2 }, -3)).toEqual({ year: 2025, month: 11 });
    expect(addMonths({ year: 2026, month: 1 }, -1)).toEqual({ year: 2025, month: 12 });
    expect(addMonths({ year: 2026, month: 12 }, -12)).toEqual({ year: 2025, month: 12 });
  });

  it('knows where a month starts and ends, leap years included', () => {
    expect(firstDay({ year: 2026, month: 2 })).toBe('2026-02-01');
    expect(lastDay({ year: 2026, month: 2 })).toBe('2026-02-28');
    expect(lastDay({ year: 2028, month: 2 })).toBe('2028-02-29');
    expect(lastDay({ year: 2026, month: 12 })).toBe('2026-12-31');
  });

  it('tells the month a date belongs to', () => {
    expect(monthOf('2026-07-15')).toEqual({ year: 2026, month: 7 });
    expect(sameMonth(monthOf('2026-07-01'), monthOf('2026-07-31'))).toBe(true);
    expect(sameMonth(monthOf('2026-07-31'), monthOf('2026-08-01'))).toBe(false);
  });

  it('writes and reads the month used in addresses', () => {
    expect(monthKey({ year: 2026, month: 3 })).toBe('2026-03');
    expect(parseMonthKey('2026-03')).toEqual({ year: 2026, month: 3 });
  });

  it.each(['2026-13', '2026-00', '2026-3', 'março', '', null, undefined])(
    'refuses "%s" as a month',
    (key) => {
      expect(parseMonthKey(key)).toBeNull();
    },
  );
});
