import { Injectable, computed, inject } from '@angular/core';
import { IsoDate } from '../api/models';
import { Session } from '../auth/session';
import { Preferences } from '../preferences';
import { Viewport } from '../viewport';
import { YearMonth, fromIso, monthOf } from './dates';

@Injectable({ providedIn: 'root' })
export class Formatter {
  private readonly preferences = inject(Preferences);
  private readonly language = this.preferences.language;
  private readonly session = inject(Session);
  private readonly viewport = inject(Viewport);
  private readonly code = computed(() => this.session.workspace()?.currency ?? 'USD');

  private readonly currency = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'currency',
        currency: this.code(),
      }),
  );
  private readonly wholeCurrency = computed(
    () =>
      new Intl.NumberFormat(this.language(), {
        style: 'currency',
        currency: this.code(),
        maximumFractionDigits: 0,
      }),
  );
  private readonly integer = computed(
    () => new Intl.NumberFormat(this.language(), { maximumFractionDigits: 0 }),
  );
  private readonly dayAndMonth = computed(
    () => new Intl.DateTimeFormat(this.language(), { day: '2-digit', month: '2-digit' }),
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
  private readonly briefDate = computed(
    () =>
      new Intl.DateTimeFormat(this.language(), {
        day: '2-digit',
        month: '2-digit',
        year: '2-digit',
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

  signed(value: number): string {
    return value > 0 ? `+${this.money(value)}` : this.money(value);
  }

  tight(value: number | null | undefined): string {
    return this.viewport.phone() ? this.wholeCurrency().format(value ?? 0) : this.money(value);
  }

  tightSigned(value: number): string {
    return value > 0 ? `+${this.tight(value)}` : this.tight(value);
  }

  whole(value: number): string {
    return this.integer().format(value);
  }

  compact(value: number): string {
    return this.compactCurrency().format(value);
  }

  amount(value: number | null | undefined): string {
    return value == null ? '' : this.decimal().format(value);
  }

  percent(value: number | null | undefined): string {
    return value == null ? '–' : this.ratio().format(value);
  }

  rate(value: number | null | undefined): string {
    return value == null ? '–' : this.fineRatio().format(value);
  }

  change(value: number | null | undefined): string {
    if (value == null) return '–';
    const arrow = value > 0 ? '▲' : value < 0 ? '▼' : '';
    const size = Math.abs(value);
    const text = size > 9.99 ? `>${this.ratio().format(9.99)}` : this.fineRatio().format(size);
    return `${arrow} ${text}`.trim();
  }

  date(iso: IsoDate | null | undefined): string {
    return iso ? this.shortDate().format(fromIso(iso)) : '';
  }

  dateShort(iso: IsoDate | null | undefined): string {
    return iso ? this.briefDate().format(fromIso(iso)) : '';
  }

  dateInMonth(iso: IsoDate | null | undefined): string {
    return iso ? this.dayAndMonth().format(fromIso(iso)) : '';
  }

  dateCell(iso: IsoDate | null | undefined): string {
    return this.viewport.phone() ? this.dateShort(iso) : this.date(iso);
  }

  period(from: IsoDate, to: IsoDate): string {
    const [fromYear, fromMonth, fromDay] = from.split('-').map(Number);
    const [toYear, toMonth, toDay] = to.split('-').map(Number);
    const wholeMonths = fromDay === 1 && toDay === new Date(toYear, toMonth, 0).getDate();
    if (!wholeMonths) return `${this.dateShort(from)} – ${this.dateShort(to)}`;
    if (fromYear === toYear && fromMonth === 1 && toMonth === 12) return String(toYear);

    const end = this.monthShort({ year: toYear, month: toMonth }, true);
    if (fromYear === toYear && fromMonth === toMonth) return end;
    const start = this.monthShort({ year: fromYear, month: fromMonth }, fromYear !== toYear);
    return `${start} – ${end}`;
  }

  dayOfWeek(iso: IsoDate): string {
    return this.weekday().format(fromIso(iso));
  }

  besideDay(iso: IsoDate, covers: 'day' | 'month' | 'year'): string {
    if (covers === 'day') return this.weekdayShort(iso);
    const month = this.monthShort(monthOf(iso));
    return covers === 'month' ? month : `${month}/${iso.slice(2, 4)}`;
  }

  weekdayShort(iso: IsoDate): string {
    return this.shortWeekday().format(fromIso(iso)).replace('.', '').toLowerCase();
  }

  month({ year, month }: YearMonth): string {
    const text = this.longMonth().format(new Date(year, month - 1, 1));
    return text.charAt(0).toUpperCase() + text.slice(1);
  }

  monthCell(month: YearMonth): string {
    return this.viewport.phone() ? this.monthShort(month, true) : this.month(month);
  }

  monthBrief(month: YearMonth): string {
    return `${this.monthShort(month)} ${month.year}`;
  }

  monthName(month: number): string {
    const text = this.onlyMonth().format(new Date(2000, month - 1, 1));
    return text.charAt(0).toUpperCase() + text.slice(1);
  }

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
