import { Injectable, Provider, inject } from '@angular/core';
import {
  DateAdapter,
  MAT_DATE_FORMATS,
  MAT_DATE_LOCALE,
  MatDateFormats,
  NativeDateAdapter,
} from '@angular/material/core';
import { MatDatepickerIntl } from '@angular/material/datepicker';
import { TranslocoService } from '@jsverse/transloco';
import { Preferences } from '../preferences';

const FORMATS: MatDateFormats = {
  parse: { dateInput: null, timeInput: null },
  display: {
    dateInput: { day: '2-digit', month: '2-digit', year: 'numeric' },
    timeInput: { hour: 'numeric', minute: 'numeric' },
    monthYearLabel: { year: 'numeric', month: 'short' },
    dateA11yLabel: { year: 'numeric', month: 'long', day: 'numeric' },
    monthYearA11yLabel: { year: 'numeric', month: 'long' },
    timeOptionLabel: { hour: 'numeric', minute: 'numeric' },
  },
};

/**
 * Reads a date the way it is typed in the language in use: day first in pt-BR, month first in
 * en-US. The separator may be `/`, `-`, `.` or nothing ("05122026"), the year may have two
 * digits or be left out (this year), and the month too (this month): "5" is the 5th.
 */
export function parseTypedDate(text: string, dayFirst: boolean, today = new Date()): Date | null {
  const cleaned = text.trim();
  if (!cleaned) return null;

  let parts = cleaned.split(/[/.\-\s]+/).filter(Boolean);
  if (parts.length === 1 && /^\d{4,8}$/.test(cleaned)) {
    parts = [cleaned.slice(0, 2), cleaned.slice(2, 4), cleaned.slice(4)].filter(Boolean);
  }
  if (parts.length === 0 || parts.length > 3 || parts.some((part) => !/^\d+$/.test(part))) {
    return null;
  }

  const [first, second, third] = parts.map(Number);
  const day = parts.length === 1 || dayFirst ? first : second;
  const month = parts.length === 1 ? today.getMonth() + 1 : dayFirst ? second : first;
  let year = third ?? today.getFullYear();
  if (parts[2]?.length === 2) year += year < 70 ? 2000 : 1900;

  const date = new Date(year, month - 1, day);
  const real =
    date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day;
  return real && year >= 1900 ? date : null;
}

@Injectable()
class TypedDateAdapter extends NativeDateAdapter {
  private readonly dayFirst = inject(Preferences).language() !== 'en-US';

  override parse(value: unknown): Date | null {
    if (typeof value !== 'string') return super.parse(value);
    // An invalid date, not null, is what tells the field that something unreadable was typed.
    return value.trim() ? (parseTypedDate(value, this.dayFirst) ?? this.invalid()) : null;
  }

  /** Portuguese abbreviates months with a full stop ("dez."), which a grid of twelve does not need. */
  override getMonthNames(style: 'long' | 'short' | 'narrow'): string[] {
    return super.getMonthNames(style).map((name) => name.replace('.', ''));
  }

  /** The calendar starts on Sunday in both languages the application speaks. */
  override getFirstDayOfWeek(): number {
    return 0;
  }
}

/** What the calendar says of its own buttons, to a screen reader and on hover, and where the words are. */
const CALENDAR_WORDS = {
  calendarLabel: 'datepicker.label',
  openCalendarLabel: 'datepicker.open',
  closeCalendarLabel: 'datepicker.close',
  prevMonthLabel: 'datepicker.previousMonth',
  nextMonthLabel: 'datepicker.nextMonth',
  prevYearLabel: 'datepicker.previousYear',
  nextYearLabel: 'datepicker.nextYear',
  prevMultiYearLabel: 'datepicker.previousYears',
  nextMultiYearLabel: 'datepicker.nextYears',
  switchToMonthViewLabel: 'datepicker.pickDay',
  switchToMultiYearViewLabel: 'datepicker.pickMonthAndYear',
} as const;

/** Material's calendar speaking the language in use; the words arrive after the dictionary loads. */
@Injectable()
class CalendarWords extends MatDatepickerIntl {
  constructor() {
    super();
    const i18n = inject(TranslocoService);
    i18n.selectTranslate<string>(CALENDAR_WORDS.calendarLabel).subscribe(() => {
      for (const [label, key] of Object.entries(CALENDAR_WORDS)) {
        this[label as keyof typeof CALENDAR_WORDS] = i18n.translate(key);
      }
      this.changes.next();
    });
  }
}

/** Calendars and date fields in the language the application is running in. */
export function provideDates(): Provider[] {
  return [
    { provide: MAT_DATE_LOCALE, useFactory: () => inject(Preferences).language() },
    { provide: DateAdapter, useClass: TypedDateAdapter },
    { provide: MAT_DATE_FORMATS, useValue: FORMATS },
    { provide: MatDatepickerIntl, useClass: CalendarWords },
  ];
}
