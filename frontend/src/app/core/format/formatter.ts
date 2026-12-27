import { Injectable, computed, inject } from '@angular/core';
import { IsoDate } from '../api/models';
import { Preferences } from '../preferences';
import { YearMonth, fromIso } from './dates';

/** Writes money, dates and percentages for the language and currency the person chose. */
@Injectable({ providedIn: 'root' })
export class Formatter {
  private readonly preferences = inject(Preferences);
  private readonly language = this.preferences.language;

  private readonly currency = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'currency',
        currency: this.preferences.currency(),
      }),
  );
  private readonly compactCurrency = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'currency',
        currency: this.preferences.currency(),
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
  private readonly shortDate = computed(
    () => new Intl.DateTimeFormat(this.language(), { day: '2-digit', month: 'short' }),
  );
  private readonly fullDate = computed(
    () => new Intl.DateTimeFormat(this.language(), { dateStyle: 'medium' }),
  );
  private readonly weekday = computed(
    () => new Intl.DateTimeFormat(this.language(), { weekday: 'long', day: 'numeric' }),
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

  date(iso: IsoDate | null | undefined): string {
    return iso ? this.fullDate().format(fromIso(iso)) : '';
  }

  dayMonth(iso: IsoDate | null | undefined): string {
    return iso ? this.shortDate().format(fromIso(iso)) : '';
  }

  dayOfWeek(iso: IsoDate): string {
    return this.weekday().format(fromIso(iso));
  }

  month({ year, month }: YearMonth): string {
    const text = this.longMonth().format(new Date(year, month - 1, 1));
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
