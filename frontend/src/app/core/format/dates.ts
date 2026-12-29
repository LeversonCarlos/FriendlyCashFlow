import { IsoDate } from '../api/models';

/** A calendar month, the unit the whole application navigates by. */
export interface YearMonth {
  year: number;
  month: number;
}

const pad = (value: number) => String(value).padStart(2, '0');

export const toIso = (date: Date): IsoDate =>
  `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;

/** Parses `yyyy-MM-dd` as a local date, so that it never slides to the previous day by time zone. */
export const fromIso = (iso: IsoDate): Date => {
  const [year, month, day] = iso.slice(0, 10).split('-').map(Number);
  return new Date(year, month - 1, day);
};

export const today = (): IsoDate => toIso(new Date());

export const addDays = (iso: IsoDate, amount: number): IsoDate => {
  const date = fromIso(iso);
  date.setDate(date.getDate() + amount);
  return toIso(date);
};

export const currentMonth = (): YearMonth => {
  const now = new Date();
  return { year: now.getFullYear(), month: now.getMonth() + 1 };
};

export const addMonths = ({ year, month }: YearMonth, amount: number): YearMonth => {
  const index = year * 12 + (month - 1) + amount;
  return { year: Math.floor(index / 12), month: (index % 12) + 1 };
};

export const sameMonth = (a: YearMonth, b: YearMonth) => a.year === b.year && a.month === b.month;

export const firstDay = ({ year, month }: YearMonth): IsoDate => `${year}-${pad(month)}-01`;

export const lastDay = ({ year, month }: YearMonth): IsoDate => toIso(new Date(year, month, 0));

export const monthOf = (iso: IsoDate): YearMonth => {
  const date = fromIso(iso);
  return { year: date.getFullYear(), month: date.getMonth() + 1 };
};

export const monthKey = ({ year, month }: YearMonth) => `${year}-${pad(month)}`;

export const parseMonthKey = (key: string | null | undefined): YearMonth | null => {
  const match = /^(\d{4})-(\d{2})$/.exec(key ?? '');
  if (!match) return null;
  const month = Number(match[2]);
  return month >= 1 && month <= 12 ? { year: Number(match[1]), month } : null;
};
