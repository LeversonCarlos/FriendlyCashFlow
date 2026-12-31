import { IsoDate } from '../api/models';
import {
  YearMonth,
  addDays,
  addMonths,
  currentMonth,
  firstDay,
  fromIso,
  lastDay,
  monthKey,
  monthOf,
  parseMonthKey,
  today,
} from './dates';

export const RANGE_PRESETS = [
  'thisMonth',
  'thisYear',
  'last30Days',
  'last6',
  'last12',
  'last2Years',
  'last3Years',
  'last5Years',
  'last10Years',
] as const;

export const AHEAD_PRESETS = [
  'thisMonth',
  'thisYear',
  'next30Days',
  'next6',
  'next12',
  'next2Years',
  'next3Years',
  'next5Years',
] as const;

export type RangePreset =
  (typeof RANGE_PRESETS)[number] | (typeof AHEAD_PRESETS)[number] | 'everything';

export interface DateRange {
  from: IsoDate;
  to: IsoDate;
  preset: RangePreset | null;
}

export const BEGINNING: IsoDate = '1990-01-01';

export function presetRange(
  preset: RangePreset,
  now: YearMonth = currentMonth(),
  day: IsoDate = today(),
): DateRange {
  const months = (count: number): [IsoDate, IsoDate] => [
    firstDay(addMonths(now, -(count - 1))),
    lastDay(now),
  ];
  const years = (count: number): [IsoDate, IsoDate] => [
    `${now.year - (count - 1)}-01-01`,
    `${now.year}-12-31`,
  ];
  const ahead = (count: number): [IsoDate, IsoDate] => [
    firstDay(now),
    lastDay(addMonths(now, count - 1)),
  ];
  const ranges: Record<RangePreset, [IsoDate, IsoDate]> = {
    thisMonth: months(1),
    thisYear: years(1),
    last30Days: [addDays(day, -29), day],
    last6: months(6),
    last12: months(12),
    last2Years: years(2),
    last3Years: years(3),
    last5Years: years(5),
    last10Years: years(10),
    next30Days: [day, addDays(day, 29)],
    next6: ahead(6),
    next12: ahead(12),
    next2Years: ahead(24),
    next3Years: ahead(36),
    next5Years: ahead(60),
    everything: [BEGINNING, lastDay(now)],
  };
  const [from, to] = ranges[preset];
  return { from, to, preset };
}

export const customRange = (from: IsoDate, to: IsoDate): DateRange =>
  from <= to ? { from, to, preset: null } : { from: to, to: from, preset: null };

export const monthRange = (month: YearMonth): DateRange => ({
  from: firstDay(month),
  to: lastDay(month),
  preset: null,
});

export function toWholeMonths(range: DateRange): DateRange {
  const from = firstDay(monthOf(range.from));
  const to = lastDay(monthOf(range.to));
  return from === range.from && to === range.to ? range : { from, to, preset: null };
}

export function singleMonth(range: Pick<DateRange, 'from' | 'to'>): YearMonth | null {
  return wholeMonths(range) === 1 ? monthOf(range.from) : null;
}

const PRESETS: readonly string[] = [...RANGE_PRESETS, ...AHEAD_PRESETS, 'everything'];
const ISO_DAY = /^\d{4}-\d{2}-\d{2}$/;

export function rangeFromParams(
  params: { get(name: string): string | null },
  fallback: RangePreset = 'thisMonth',
): DateRange {
  const preset = params.get('period');
  if (preset && PRESETS.includes(preset)) return presetRange(preset as RangePreset);
  const month = parseMonthKey(params.get('m'));
  if (month) return monthRange(month);
  const from = params.get('from');
  const to = params.get('to');
  if (from && to && ISO_DAY.test(from) && ISO_DAY.test(to)) return customRange(from, to);
  return presetRange(fallback);
}

export function rangeParams(range: DateRange): {
  period: string | null;
  m: string | null;
  from: IsoDate | null;
  to: IsoDate | null;
} {
  const none = { period: null, m: null, from: null, to: null };
  if (range.preset && range.preset !== 'thisMonth') return { ...none, period: range.preset };
  const month = singleMonth(range);
  if (month) return { ...none, m: monthKey(month) };
  return { ...none, from: range.from, to: range.to };
}

export function wholeMonths({ from, to }: Pick<DateRange, 'from' | 'to'>): number | null {
  const start = monthOf(from);
  const end = monthOf(to);
  if (from !== firstDay(start) || to !== lastDay(end)) return null;
  return (end.year - start.year) * 12 + (end.month - start.month) + 1;
}

export function shiftRange(range: DateRange, direction: 1 | -1): DateRange {
  const months = wholeMonths(range);
  if (months !== null) {
    return {
      from: firstDay(addMonths(monthOf(range.from), direction * months)),
      to: lastDay(addMonths(monthOf(range.to), direction * months)),
      preset: null,
    };
  }
  const day = 24 * 60 * 60 * 1000;
  const utc = (iso: IsoDate) => {
    const date = fromIso(iso);
    return Date.UTC(date.getFullYear(), date.getMonth(), date.getDate());
  };
  const days = Math.round((utc(range.to) - utc(range.from)) / day) + 1;
  return {
    from: addDays(range.from, direction * days),
    to: addDays(range.to, direction * days),
    preset: null,
  };
}
