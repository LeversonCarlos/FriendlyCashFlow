import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  computed,
  inject,
  model,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { DateAdapter } from '@angular/material/core';
import {
  MatCalendar,
  MatDatepicker,
  MatDatepickerActions,
  MatDatepickerInput,
  MatDatepickerIntl,
  yearsPerPage,
} from '@angular/material/datepicker';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { YearMonth, addMonths, currentMonth } from '../core/format/dates';
import { Formatter } from '../core/format/formatter';
import { Viewport } from '../core/viewport';
import { Icon } from './icon';

/**
 * The top of the calendar when it chooses a month. Material's own header leads from the months
 * to the days, which a month has no use for; this one only goes between the months of a year
 * and the years, with the arrows moving a year (or a page of years) at a time.
 */
@Component({
  selector: 'fcf-month-calendar-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, Icon],
  styles: `
    :host {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 8px 8px 0;
    }
    .period {
      font-size: 1rem;
      font-weight: 600;
      font-variant-numeric: tabular-nums;
    }
  `,
  template: `
    <button
      matIconButton
      type="button"
      [attr.aria-label]="years() ? words.prevMultiYearLabel : words.prevYearLabel"
      (click)="move(-1)"
    >
      <fcf-icon name="chevron-left" />
    </button>
    <button
      matButton
      type="button"
      class="period"
      aria-live="polite"
      [attr.aria-label]="years() ? null : words.switchToMultiYearViewLabel + ': ' + period()"
      (click)="toggle()"
    >
      {{ period() }}
    </button>
    <button
      matIconButton
      type="button"
      [attr.aria-label]="years() ? words.nextMultiYearLabel : words.nextYearLabel"
      (click)="move(1)"
    >
      <fcf-icon name="chevron-right" />
    </button>
  `,
})
export class MonthCalendarHeader {
  private readonly calendar = inject<MatCalendar<Date>>(MatCalendar);
  private readonly dates = inject<DateAdapter<Date>>(DateAdapter);
  protected readonly words = inject(MatDatepickerIntl);

  constructor() {
    const changes = inject(ChangeDetectorRef);
    // The calendar moves on its own too (a year is picked, an arrow key is pressed).
    this.calendar.stateChanges.pipe(takeUntilDestroyed()).subscribe(() => changes.markForCheck());
  }

  protected years(): boolean {
    return this.calendar.currentView === 'multi-year';
  }

  /** The year whose months are shown, or the first and the last of the page of years. */
  protected period(): string {
    const year = this.dates.getYear(this.calendar.activeDate);
    if (!this.years()) return String(year);
    const first = year - (((year % yearsPerPage) + yearsPerPage) % yearsPerPage);
    return `${first} – ${first + yearsPerPage - 1}`;
  }

  protected toggle(): void {
    this.calendar.currentView = this.years() ? 'year' : 'multi-year';
  }

  protected move(direction: 1 | -1): void {
    this.calendar.activeDate = this.dates.addCalendarYears(
      this.calendar.activeDate,
      direction * (this.years() ? yearsPerPage : 1),
    );
  }
}

/**
 * The month a screen is about. It sits at the right end of the bar of every screen that has
 * one. The arrows move a month at a time; the name opens Material's calendar on its view of a
 * year, where a click on a month chooses it, the year at the top leads to any other year, and
 * "current month" brings the screen back to today. On a phone the calendar opens as a sheet.
 */
@Component({
  selector: 'fcf-month-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButtonModule,
    MatDatepicker,
    MatDatepickerActions,
    MatDatepickerInput,
    MatTooltipModule,
    TranslocoDirective,
    Icon,
  ],
  host: { '(keydown.arrowLeft)': 'step(-1)', '(keydown.arrowRight)': 'step(1)' },
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: 2px;
    }
    .anchor {
      position: relative;
    }
    .name {
      justify-content: center;
      min-width: 17ch;
      border-color: transparent;
      background: none;
      font-size: 1rem;
      font-weight: 600;
    }
    // Material's calendar belongs to a field. This one has no field to show: the name of the
    // month is the control, and the input only tells the calendar where to open and what is
    // chosen.
    input {
      position: absolute;
      inset: 0;
      width: 100%;
      border: 0;
      opacity: 0;
      pointer-events: none;
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <button
        matIconButton
        type="button"
        [attr.aria-label]="t('common.previousMonth')"
        (click)="step(-1)"
      >
        <fcf-icon name="chevron-left" />
      </button>

      <span class="anchor">
        <button
          type="button"
          class="bar-control name"
          aria-haspopup="dialog"
          [attr.aria-expanded]="calendar.opened"
          [matTooltip]="t('common.pickMonth')"
          (click)="calendar.open()"
        >
          <span aria-live="polite">{{ label() }}</span>
          <fcf-icon class="chevron" name="chevron-down" [size]="14" />
        </button>
        <input tabindex="-1" aria-hidden="true" [matDatepicker]="calendar" [value]="date()" />
      </span>

      <mat-datepicker
        #calendar
        startView="year"
        panelClass="month-calendar"
        [calendarHeaderComponent]="header"
        [startAt]="date()"
        [touchUi]="viewport.phone()"
        (monthSelected)="pick($event, calendar)"
      >
        <mat-datepicker-actions>
          <button matButton type="button" (click)="month.set(now()); calendar.close()">
            {{ t('common.thisMonth') }}
          </button>
        </mat-datepicker-actions>
      </mat-datepicker>

      <button
        matIconButton
        type="button"
        [attr.aria-label]="t('common.nextMonth')"
        (click)="step(1)"
      >
        <fcf-icon name="chevron-right" />
      </button>
    </ng-container>
  `,
})
export class MonthPicker {
  private readonly fmt = inject(Formatter);
  protected readonly viewport = inject(Viewport);

  readonly month = model.required<YearMonth>();

  protected readonly header = MonthCalendarHeader;
  protected readonly now = currentMonth;
  protected readonly label = computed(() => this.fmt.month(this.month()));
  /** The first day of the month, which is how a calendar of days knows a month. */
  protected readonly date = computed(() => new Date(this.month().year, this.month().month - 1, 1));

  protected step(amount: number): void {
    this.month.update((value) => addMonths(value, amount));
  }

  /** A month was clicked: that is the whole choice, so the calendar closes without asking for a day. */
  protected pick(date: Date, calendar: MatDatepicker<Date>): void {
    this.month.set({ year: date.getFullYear(), month: date.getMonth() + 1 });
    calendar.close();
  }
}
