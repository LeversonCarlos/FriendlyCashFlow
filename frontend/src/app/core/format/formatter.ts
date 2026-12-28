import { Injectable, computed, inject } from '@angular/core';
import { IsoDate } from '../api/models';
import { Session } from '../auth/session';
import { Preferences } from '../preferences';
import { YearMonth, fromIso } from './dates';

/** Writes money, dates and percentages for the language of the person and the currency of the workspace. */
@Injectable({ providedIn: 'root' })
export class Formatter {
  private readonly preferences = inject(Preferences);
  private readonly language = this.preferences.language;
  private readonly session = inject(Session);
  /** Before anyone signs in no amount is shown; the fallback only keeps the formatter valid. */
  private readonly code = computed(() => this.session.workspace()?.currency ?? 'USD');

  private readonly currency = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'currency',
        currency: this.code(),
      }),
  );
  private readonly compactCurrency = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'currency',
        currency: this.code(),
        notation: 'compact',
        maximumFractionDigits: 1,
      }),
  );
  private readonly decimal = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      }),
  );
  private readonly ratio = computed(
    () => new Intl.NumberFormat(this.language(), { style: 'percent', maximumFractionDigits: 0 }),
  );
  private readonly fineRatio = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'percent',
        minimumFractionDigits: 1,
        maximumFractionDigits: 1,
      }),
  );
  private readonly onlyMonth = computed(
    () => new Intl.DateTimeFormat(this.language(), { month: 'long' }),
  );
  private readonly shortDate = computed(
    () =>
      new Intl.DateTimeFormat(this.language(), {
        day: '2-digit',
        month: '2-digit',
        year: 'numeric',
      }),
  );
  private readonly weekday = computed(
    () => new Intl.DateTimeFormat(this.language(), { weekday: 'long', day: 'numeric' }),
  );
  private readonly shortWeekday = computed(
    () => new Intl.DateTimeFormat(this.language(), { weekday: 'short' }),
  );
  private readonly longMonth = computed(
    () => new Intl.DateTimeFormat(this.language(), { month: 'long', year: 'numeric' }),
  );
  private readonly shortMonth = computed(
    () => new Intl.DateTimeFormat(this.language(), { month: 'short' }),
  );
  private readonly dateTime = computed(
    () => new Intl.DateTimeFormat(this.language(), { dateStyle: 'short', timeStyle: 'short' }),
  );

  money(value: number | null | undefined): string {
    return this.currency().format(value ?? 0);
  }

  /** Money with an explicit plus sign for what comes in; what goes out keeps the minus. */
  signed(value: number): string {
    return value > 0 ? `+${this.money(value)}` : this.money(value);
  }

  /** "R$ 12,3 mil": for chart axes and tight spaces. */
  compact(value: number): string {
    return this.compactCurrency().format(value);
  }

  /** The amount without the currency symbol, as shown inside an input. */
  amount(value: number | null | undefined): string {
    return value == null ? '' : this.decimal().format(value);
  }

  percent(value: number | null | undefined): string {
    return value == null ? '–' : this.ratio().format(value);
  }

  /** A rate with one decimal, "4,8%": for inflation, yields and shares, where the decimal matters. */
  rate(value: number | null | undefined): string {
    return value == null ? '–' : this.fineRatio().format(value);
  }

  /** How much something grew or shrank against what it is compared with: "▲ 4,8%", "▼ 2,1%". */
  change(value: number | null | undefined): string {
    if (value == null) return '–';
    const arrow = value > 0 ? '▲' : value < 0 ? '▼' : '';
    // Past ten times as much the exact figure says nothing more: R$ 17 to R$ 3.000 is "a lot".
    const size = Math.abs(value);
    const text = size > 9.99 ? `>${this.ratio().format(9.99)}` : this.fineRatio().format(size);
    return `${arrow} ${text}`.trim();
  }

  /**
   * A whole date, the short way of the language: "05/12/2026". It is the only way a date with
   * its year is written, so that every one reads the same and takes the same room in a column.
   */
  date(iso: IsoDate | null | undefined): string {
    return iso ? this.shortDate().format(fromIso(iso)) : '';
  }

  dayOfWeek(iso: IsoDate): string {
    return this.weekday().format(fromIso(iso));
  }

  /** "qui", "Thu": beside the number of the day in a statement. */
  weekdayShort(iso: IsoDate): string {
    return this.shortWeekday().format(fromIso(iso)).replace('.', '').toLowerCase();
  }

  month({ year, month }: YearMonth): string {
    const text = this.longMonth().format(new Date(year, month - 1, 1));
    return text.charAt(0).toUpperCase() + text.slice(1);
  }

  /** "Março": a month of any year, as in what every March usually costs. */
  monthName(month: number): string {
    const text = this.onlyMonth().format(new Date(2000, month - 1, 1));
    return text.charAt(0).toUpperCase() + text.slice(1);
  }

  /** "jan", or "jan 26" when the year matters. */
  monthShort({ year, month }: YearMonth, withYear = false): string {
    const text = this.shortMonth()
      .format(new Date(year, month - 1, 1))
      .replace('.', '');
    return withYear ? `${text} ${String(year).slice(2)}` : text;
  }

  timestamp(iso: string | null | undefined): string {
    return iso ? this.dateTime().format(new Date(iso)) : '';
  }
}
