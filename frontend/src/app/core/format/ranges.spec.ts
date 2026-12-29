import {
  AHEAD_PRESETS,
  RANGE_PRESETS,
  customRange,
  presetRange,
  rangeFromParams,
  rangeParams,
  shiftRange,
  singleMonth,
  toWholeMonths,
  wholeMonths,
} from './ranges';

const DECEMBER = { year: 2026, month: 12 };

describe('periods', () => {
  it('counts the months of "the last N" with the current one included', () => {
    expect(presetRange('last6', DECEMBER)).toMatchObject({ from: '2026-07-01', to: '2026-12-31' });
    expect(presetRange('last12', DECEMBER)).toMatchObject({ from: '2026-01-01', to: '2026-12-31' });
    expect(presetRange('last12', { year: 2026, month: 3 })).toMatchObject({
      from: '2025-04-01',
      to: '2026-03-31',
    });
  });

  it('takes whole calendar years', () => {
    expect(presetRange('thisYear', DECEMBER)).toMatchObject({
      from: '2026-01-01',
      to: '2026-12-31',
    });
    expect(presetRange('thisMonth', DECEMBER)).toMatchObject({
      from: '2026-12-01',
      to: '2026-12-31',
    });
    expect(presetRange('last2Years', DECEMBER).from).toBe('2025-01-01');
    expect(presetRange('last3Years', DECEMBER).from).toBe('2024-01-01');
    expect(presetRange('last5Years', DECEMBER).from).toBe('2022-01-01');
    expect(presetRange('last10Years', DECEMBER).from).toBe('2017-01-01');
  });

  it('remembers which ready-made period it came from, and that a custom one came from none', () => {
    for (const preset of [...RANGE_PRESETS, ...AHEAD_PRESETS]) {
      expect(presetRange(preset, DECEMBER).preset).toBe(preset);
    }
    expect(customRange('2026-01-10', '2026-02-20').preset).toBeNull();
  });

  it('looks ahead as far as it looks back', () => {
    expect(presetRange('next3Years', DECEMBER)).toMatchObject({
      from: '2026-12-01',
      to: '2029-11-30',
    });
    expect(presetRange('next5Years', DECEMBER)).toMatchObject({
      from: '2026-12-01',
      to: '2031-11-30',
    });
  });

  it('turns loose days into the months they touch', () => {
    expect(toWholeMonths(customRange('2026-01-10', '2026-02-20'))).toEqual({
      from: '2026-01-01',
      to: '2026-02-28',
      preset: null,
    });
    const whole = presetRange('last6', DECEMBER);
    expect(toWholeMonths(whole)).toBe(whole);
  });

  it('knows when a period is exactly one month', () => {
    expect(singleMonth({ from: '2026-10-01', to: '2026-10-31' })).toEqual({
      year: 2026,
      month: 10,
    });
    expect(singleMonth({ from: '2026-10-01', to: '2026-11-30' })).toBeNull();
    expect(singleMonth({ from: '2026-10-02', to: '2026-10-31' })).toBeNull();
  });

  it('writes a period into an address in its shortest form and reads it back', () => {
    const read = (params: Record<string, string | null>) =>
      rangeFromParams({ get: (name) => params[name] ?? null });

    expect(rangeParams(presetRange('last10Years', DECEMBER))).toEqual({
      period: 'last10Years',
      m: null,
      from: null,
      to: null,
    });
    expect(rangeParams(customRange('2001-03-01', '2001-03-31'))).toEqual({
      period: null,
      m: '2001-03',
      from: null,
      to: null,
    });
    expect(rangeParams(customRange('2026-01-10', '2026-02-20'))).toEqual({
      period: null,
      m: null,
      from: '2026-01-10',
      to: '2026-02-20',
    });

    expect(read({ m: '2001-03' })).toMatchObject({ from: '2001-03-01', to: '2001-03-31' });
    expect(read({ from: '2026-01-10', to: '2026-02-20' })).toMatchObject({
      from: '2026-01-10',
      to: '2026-02-20',
    });
    expect(read({ period: 'last12' }).preset).toBe('last12');
    // An address that names no period, or one that does not exist, opens on the usual one.
    expect(read({ period: 'forever' }).preset).toBe('thisMonth');
    expect(read({ from: 'yesterday', to: '2026-02-20' }).preset).toBe('thisMonth');
  });

  it('puts two dates in order when they are given backwards', () => {
    expect(customRange('2026-05-01', '2026-01-01')).toEqual({
      from: '2026-01-01',
      to: '2026-05-01',
      preset: null,
    });
  });

  it('counts back thirty days, today included', () => {
    expect(presetRange('last30Days', DECEMBER, '2026-12-29')).toMatchObject({
      from: '2026-11-30',
      to: '2026-12-29',
    });
  });

  it('looks ahead from the current month', () => {
    expect(presetRange('next6', DECEMBER)).toMatchObject({ from: '2026-12-01', to: '2027-05-31' });
    expect(presetRange('next2Years', DECEMBER).to).toBe('2028-11-30');
  });

  it('knows a period of whole months from one of loose days', () => {
    expect(wholeMonths(presetRange('last6', DECEMBER))).toBe(6);
    expect(wholeMonths(customRange('2026-02-01', '2026-02-28'))).toBe(1);
    expect(wholeMonths(customRange('2026-02-01', '2026-02-27'))).toBeNull();
  });

  it('walks to the period of the same length before or after', () => {
    expect(shiftRange(customRange('2026-01-01', '2026-01-31'), -1)).toEqual({
      from: '2025-12-01',
      to: '2025-12-31',
      preset: null,
    });
    expect(shiftRange(customRange('2026-01-01', '2026-01-31'), 1)).toMatchObject({
      from: '2026-02-01',
      to: '2026-02-28',
    });
    expect(shiftRange(presetRange('last6', DECEMBER), -1)).toMatchObject({
      from: '2026-01-01',
      to: '2026-06-30',
    });
    expect(shiftRange(presetRange('thisYear', DECEMBER), -1)).toMatchObject({
      from: '2025-01-01',
      to: '2025-12-31',
    });
  });

  it('walks loose days by as many days as the period has', () => {
    expect(shiftRange(customRange('2026-03-10', '2026-03-19'), 1)).toMatchObject({
      from: '2026-03-20',
      to: '2026-03-29',
    });
    expect(shiftRange(presetRange('last30Days', DECEMBER, '2026-12-29'), -1)).toMatchObject({
      from: '2026-10-31',
      to: '2026-11-29',
    });
  });
});
