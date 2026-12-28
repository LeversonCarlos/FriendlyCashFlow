import { IsoDate } from '../api/models';
import {
  YearMonth,
  addMonths,
  currentMonth,
  firstDay,
  fromIso,
  lastDay,
  monthOf,
  toIso,
} from './dates';

/** The ready-made periods every screen with a range offers, in the order they are listed. */
export const RANGE_PRESETS = [
  'last6',
  'last12',
  'last24',
  'thisYear',
  'lastYear',
  'last5Years',
  'last10Years',
  'everything',
] as const;
export type RangePreset = (typeof RANGE_PRESETS)[number];

/** A period between two days. `preset` is kept while it came from a ready-made one, for its name. */
export interface DateRange {
  from: IsoDate;
  to: IsoDate;
  preset: RangePreset | null;
}

/** The ledger goes back as far as the person kept one; "everything" starts before that. */
const BEGINNING: IsoDate = '1990-01-01';

export function presetRange(preset: RangePreset, now: YearMonth = currentMonth()): DateRange {
  const months = (count: number) => firstDay(addMonths(now, -(count - 1)));
  const ranges: Record<RangePreset, [IsoDate, IsoDate]> = {
    last6: [months(6), lastDay(now)],
    last12: [months(12), lastDay(now)],
    last24: [months(24), lastDay(now)],
    thisYear: [`${now.year}-01-01`, `${now.year}-12-31`],
    lastYear: [`${now.year - 1}-01-01`, `${now.year - 1}-12-31`],
    last5Years: [`${now.year - 4}-01-01`, `${now.year}-12-31`],
    last10Years: [`${now.year - 9}-01-01`, `${now.year}-12-31`],
    everything: [BEGINNING, lastDay(now)],
  };
  const [from, to] = ranges[preset];
  return { from, to, preset };
}

export const customRange = (from: IsoDate, to: IsoDate): DateRange =>
  from <= to ? { from, to, preset: null } : { from: to, to: from, preset: null };

/** The same days, a number of years earlier: this March against last March. */
export function yearsBefore({ from, to }: DateRange, years = 1): DateRange {
  const shift = (iso: IsoDate) => {
    const date = fromIso(iso);
    // The last day of February stays the last day of February across leap years.
    const month = { year: date.getFullYear() - years, month: date.getMonth() + 1 };
    return iso === lastDay(monthOf(iso))
      ? lastDay(month)
      : toIso(new Date(month.year, month.month - 1, date.getDate()));
  };
  return { from: shift(from), to: shift(to), preset: null };
}

/** The stretch of the same number of months that ends right before this one starts. */
export function justBefore({ from, to }: DateRange): DateRange {
  const start = monthOf(from);
  const end = monthOf(to);
  const months = (end.year - start.year) * 12 + (end.month - start.month) + 1;
  return {
    from: firstDay(addMonths(start, -months)),
    to: lastDay(addMonths(start, -1)),
    preset: null,
  };
}
