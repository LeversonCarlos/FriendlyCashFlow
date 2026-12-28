import { RANGE_PRESETS, customRange, justBefore, presetRange, yearsBefore } from './ranges';

const DECEMBER = { year: 2026, month: 12 };

describe('periods', () => {
  it('counts the months of "the last N" with the current one included', () => {
    expect(presetRange('last6', DECEMBER)).toMatchObject({ from: '2026-07-01', to: '2026-12-31' });
    expect(presetRange('last12', DECEMBER)).toMatchObject({ from: '2026-01-01', to: '2026-12-31' });
    expect(presetRange('last24', DECEMBER)).toMatchObject({ from: '2025-01-01', to: '2026-12-31' });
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
    expect(presetRange('lastYear', DECEMBER)).toMatchObject({
      from: '2025-01-01',
      to: '2025-12-31',
    });
    expect(presetRange('last5Years', DECEMBER).from).toBe('2022-01-01');
    expect(presetRange('last10Years', DECEMBER).from).toBe('2017-01-01');
  });

  it('remembers which ready-made period it came from, and that a custom one came from none', () => {
    for (const preset of RANGE_PRESETS) {
      expect(presetRange(preset, DECEMBER).preset).toBe(preset);
    }
    expect(customRange('2026-01-10', '2026-02-20').preset).toBeNull();
  });

  it('puts two dates in order when they are given backwards', () => {
    expect(customRange('2026-05-01', '2026-01-01')).toEqual({
      from: '2026-01-01',
      to: '2026-05-01',
      preset: null,
    });
  });

  it('finds the same days of the year before', () => {
    expect(yearsBefore(presetRange('last6', DECEMBER))).toEqual({
      from: '2025-07-01',
      to: '2025-12-31',
      preset: null,
    });
    expect(yearsBefore(customRange('2026-03-10', '2026-04-15'))).toMatchObject({
      from: '2025-03-10',
      to: '2025-04-15',
    });
  });

  it('keeps the end of February at the end of February across leap years', () => {
    expect(yearsBefore(customRange('2028-02-01', '2028-02-29')).to).toBe('2027-02-28');
    expect(yearsBefore(customRange('2029-02-01', '2029-02-28')).to).toBe('2028-02-29');
  });

  it('finds the stretch of the same length that comes right before', () => {
    expect(justBefore(presetRange('last6', DECEMBER))).toEqual({
      from: '2026-01-01',
      to: '2026-06-30',
      preset: null,
    });
    expect(justBefore(presetRange('thisYear', DECEMBER))).toMatchObject({
      from: '2025-01-01',
      to: '2025-12-31',
    });
    expect(justBefore(customRange('2026-01-01', '2026-01-31'))).toMatchObject({
      from: '2025-12-01',
      to: '2025-12-31',
    });
  });
});
