import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoDirective } from '@jsverse/transloco';
import { IsoDate } from '../core/api/models';
import { monthOf } from '../core/format/dates';
import { Formatter } from '../core/format/formatter';
import {
  AHEAD_PRESETS,
  DateRange,
  RANGE_PRESETS,
  RangePreset,
  customRange,
  presetRange,
  shiftRange,
  toWholeMonths,
  wholeMonths,
} from '../core/format/ranges';
import { Translator } from '../core/translator';
import { Viewport } from '../core/viewport';
import { Drop } from './drop';
import { DateField } from './forms/date-field';
import { Icon } from './icon';

const pad = (value: number) => String(value).padStart(2, '0');

/**
 * The period a screen is about: the same control, with the same panel, on every screen that
 * has one. It is one element that says what is on screen ("Dezembro de 2026", "Últimos 12
 * meses", "03/2016 até 02/2026"). A click opens the arrows that walk to the period before or
 * after, of the same length, the periods used the most, and two dates for any other one.
 *
 * What changes from screen to screen is only what the screen can show: one about what is still
 * to come says `ahead` and its ready-made periods start today; one that works by whole months
 * says `months` and gets the months its dates touch.
 */
@Component({
  selector: 'fcf-period-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, TranslocoDirective, DateField, Drop, Icon],
  host: {
    '(keydown.arrowLeft)': 'step(-1)',
    '(keydown.arrowRight)': 'step(1)',
  },
  styles: `
    // As wide as its two dates ask for; in the sheet of a phone, as wide as the screen.
    .wide {
      width: 380px;
    }
    .walk {
      display: flex;
      align-items: center;
      gap: 4px;
      padding: 6px;
      border-bottom: 1px solid var(--fcf-line);

      strong {
        flex: 1;
        font-weight: 600;
        font-variant-numeric: tabular-nums;
        text-align: center;
      }
    }
    .presets {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      padding: 6px;

      button {
        display: flex;
        align-items: center;
        gap: 8px;
        min-height: 36px;
        white-space: nowrap;
        padding: 0 10px;
        border: 0;
        border-radius: var(--fcf-radius-control);
        background: none;
        text-align: left;
        cursor: pointer;

        &:hover {
          background: var(--fcf-surface-sunken);
        }

        &[aria-pressed='true'] {
          background: var(--fcf-brand-soft);
          color: var(--fcf-brand-strong);
          font-weight: 600;
        }
      }
    }
    .custom {
      display: grid;
      // A date field does not shrink below what a full date and its calendar button need.
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 10px;
      padding: 14px;
      border-top: 1px solid var(--fcf-line);

      .apply {
        grid-column: 1 / -1;
        justify-self: end;
      }
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <button
        #origin
        type="button"
        class="bar-control"
        aria-haspopup="dialog"
        [attr.aria-expanded]="drop.opened()"
        [attr.aria-label]="t('ranges.label') + ': ' + name()"
        (click)="unfold(drop)"
      >
        <fcf-icon name="calendar" [size]="16" />
        <span>{{ name() }}</span>
        <fcf-icon class="chevron" name="chevron-down" [size]="14" />
      </button>

      <fcf-drop #drop [origin]="origin" [label]="t('ranges.label')">
        <div [class.wide]="!viewport.phone()">
          <div class="walk">
            <button
              matIconButton
              type="button"
              [disabled]="!walks()"
              [attr.aria-label]="t('ranges.previous')"
              (click)="step(-1)"
            >
              <fcf-icon name="chevron-left" />
            </button>
            <strong aria-live="polite">{{ name() }}</strong>
            <button
              matIconButton
              type="button"
              [disabled]="!walks()"
              [attr.aria-label]="t('ranges.next')"
              (click)="step(1)"
            >
              <fcf-icon name="chevron-right" />
            </button>
          </div>

          <div class="presets">
            @for (preset of presets(); track preset) {
              <button
                type="button"
                [attr.aria-pressed]="chosen() === preset"
                (click)="choose(preset, drop)"
              >
                {{ t('ranges.presets.' + preset) }}
                @if (chosen() === preset) {
                  <fcf-icon name="check" [size]="16" />
                }
              </button>
            }
          </div>

          <div class="custom">
            <fcf-date-field [label]="t('ranges.from')" [(value)]="from" />
            <fcf-date-field [label]="t('ranges.to')" [(value)]="to" />
            <button
              matButton="filled"
              class="apply"
              type="button"
              [disabled]="!from() || !to()"
              (click)="applyCustom(drop)"
            >
              {{ t('ranges.apply') }}
            </button>
          </div>
        </div>
      </fcf-drop>
    </ng-container>
  `,
})
export class PeriodPicker {
  private readonly fmt = inject(Formatter);
  private readonly translator = inject(Translator);
  protected readonly viewport = inject(Viewport);

  readonly range = model<DateRange>(presetRange('thisMonth'));
  /** For a screen about what is still to come: the ready-made periods start today. */
  readonly ahead = input(false, { transform: booleanAttribute });
  /** For a screen that can also look at the whole history, with no limit of dates. */
  readonly everything = input(false, { transform: booleanAttribute });
  /** For a screen that works by whole months: a period becomes the months its dates touch. */
  readonly months = input(false, { transform: booleanAttribute });

  protected readonly from = signal<IsoDate | null>(null);
  protected readonly to = signal<IsoDate | null>(null);

  protected readonly presets = computed<readonly RangePreset[]>(() => {
    if (this.ahead()) return AHEAD_PRESETS;
    return this.everything() ? [...RANGE_PRESETS, 'everything'] : RANGE_PRESETS;
  });

  /**
   * The ready-made period on screen. The current month and the current year are recognised by
   * their dates too: walking back to them, or arriving by an address, is choosing them.
   */
  protected readonly chosen = computed<RangePreset | null>(() => {
    const { from, to, preset } = this.range();
    if (preset) return preset;
    const same = (other: DateRange) => other.from === from && other.to === to;
    if (same(presetRange('thisMonth'))) return 'thisMonth';
    return same(presetRange('thisYear')) ? 'thisYear' : null;
  });

  /** A period with no limits has no neighbour to walk to. */
  protected readonly walks = computed(() => this.range().preset !== 'everything');

  /** The dates of the period, said the shortest way they can be: a month, a year, two ends. */
  private readonly span = computed(() => {
    const { from, to } = this.range();
    const start = monthOf(from);
    const end = monthOf(to);
    const brief = this.viewport.phone();
    const months = wholeMonths({ from, to });
    if (months === 1) return brief ? this.fmt.monthBrief(start) : this.fmt.month(start);
    if (months === 12 && start.month === 1) return String(start.year);

    const ends =
      months !== null
        ? [`${pad(start.month)}/${start.year}`, `${pad(end.month)}/${end.year}`]
        : brief
          ? [this.fmt.dateShort(from), this.fmt.dateShort(to)]
          : [this.fmt.date(from), this.fmt.date(to)];
    return this.translator.text('ranges.span', { from: ends[0], to: ends[1] });
  });

  /**
   * What the control says, on its button and between its arrows: the name of a period that
   * moves with today ("Últimos 12 meses"), or the dates of any other.
   */
  protected readonly name = computed(() => {
    const preset = this.range().preset;
    const named = preset !== null && preset !== 'thisMonth' && preset !== 'thisYear';
    return named ? this.translator.text(`ranges.presets.${preset}`) : this.span();
  });

  protected unfold(drop: Drop): void {
    this.from.set(this.range().from);
    this.to.set(this.range().to);
    drop.toggle();
  }

  /** The panel stays open while the arrows walk: one click after the other. */
  protected step(direction: 1 | -1): void {
    if (this.walks()) this.write(shiftRange(this.range(), direction));
  }

  protected choose(preset: RangePreset, drop: Drop): void {
    this.write(presetRange(preset));
    drop.close();
  }

  protected applyCustom(drop: Drop): void {
    const from = this.from();
    const to = this.to();
    if (!from || !to) return;
    this.write(customRange(from, to));
    drop.close();
  }

  private write(range: DateRange): void {
    const written = this.months() ? toWholeMonths(range) : range;
    this.range.set(written);
    this.from.set(written.from);
    this.to.set(written.to);
  }
}
