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

@Component({
  selector: 'fcf-period-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, TranslocoDirective, DateField, Drop, Icon],
  host: {
    '(keydown.arrowLeft)': 'step(-1)',
    '(keydown.arrowRight)': 'step(1)',
  },
  styles: `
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
  readonly ahead = input(false, { transform: booleanAttribute });
  readonly everything = input(false, { transform: booleanAttribute });
  readonly months = input(false, { transform: booleanAttribute });

  protected readonly from = signal<IsoDate | null>(null);
  protected readonly to = signal<IsoDate | null>(null);

  protected readonly presets = computed<readonly RangePreset[]>(() => {
    if (this.ahead()) return AHEAD_PRESETS;
    return this.everything() ? [...RANGE_PRESETS, 'everything'] : RANGE_PRESETS;
  });

  protected readonly chosen = computed<RangePreset | null>(() => {
    const { from, to, preset } = this.range();
    if (preset) return preset;
    const same = (other: DateRange) => other.from === from && other.to === to;
    if (same(presetRange('thisMonth'))) return 'thisMonth';
    return same(presetRange('thisYear')) ? 'thisYear' : null;
  });

  protected readonly walks = computed(() => this.range().preset !== 'everything');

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
