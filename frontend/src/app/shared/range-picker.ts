import { CdkConnectedOverlay, CdkOverlayOrigin } from '@angular/cdk/overlay';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { IsoDate } from '../core/api/models';
import { Formatter } from '../core/format/formatter';
import {
  DateRange,
  RANGE_PRESETS,
  RangePreset,
  customRange,
  presetRange,
} from '../core/format/ranges';
import { DateField } from './forms/date-field';
import { Icon } from './icon';
import { BELOW } from './pickers/option-filter';

/**
 * The period a screen is about, wherever it is a range and not a single month: a ready-made
 * one (last 12 months, this year…) or any two dates.
 */
@Component({
  selector: 'fcf-range-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    CdkConnectedOverlay,
    CdkOverlayOrigin,
    MatButtonModule,
    TranslocoDirective,
    DateField,
    Icon,
  ],
  styles: `
    .presets {
      display: flex;
      flex-direction: column;
      padding: 4px 0;

      button {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: 16px;
        padding: 7px 14px;
        border: 0;
        background: none;
        text-align: left;
        cursor: pointer;

        &:hover {
          background: var(--fcf-surface-sunken);
        }

        &[aria-pressed='true'] {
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

      .caption {
        grid-column: 1 / -1;
        color: var(--fcf-ink-soft);
        font-size: 0.86rem;
      }

      .apply {
        grid-column: 1 / -1;
        justify-self: end;
      }
    }
    .popover {
      width: 432px;
      max-width: calc(100vw - 24px);
      max-height: none;
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <button
        #origin="cdkOverlayOrigin"
        cdkOverlayOrigin
        type="button"
        class="bar-control"
        aria-haspopup="dialog"
        [attr.aria-expanded]="open()"
        [attr.aria-label]="t('ranges.label')"
        (click)="toggle()"
      >
        <fcf-icon name="calendar" [size]="16" />
        <span>{{ summary() }}</span>
        <fcf-icon class="chevron" name="chevron-down" [size]="14" />
      </button>

      <ng-template
        cdkConnectedOverlay
        cdkConnectedOverlayHasBackdrop
        cdkConnectedOverlayBackdropClass="cdk-overlay-transparent-backdrop"
        [cdkConnectedOverlayOrigin]="origin"
        [cdkConnectedOverlayOpen]="open()"
        [cdkConnectedOverlayPositions]="positions"
        (backdropClick)="open.set(false)"
        (detach)="open.set(false)"
        (overlayKeydown)="$event.key === 'Escape' && open.set(false)"
      >
        <div class="popover" role="dialog" [attr.aria-label]="t('ranges.label')">
          <div class="presets">
            @for (preset of presets(); track preset) {
              <button
                type="button"
                [attr.aria-pressed]="range().preset === preset"
                (click)="choose(preset)"
              >
                {{ t('ranges.presets.' + preset) }}
                @if (range().preset === preset) {
                  <fcf-icon name="check" [size]="16" />
                }
              </button>
            }
          </div>
          <div class="custom">
            <span class="caption">{{ t('ranges.custom') }}</span>
            <fcf-date-field [label]="t('ranges.from')" [(value)]="from" />
            <fcf-date-field [label]="t('ranges.to')" [(value)]="to" />
            <button
              matButton="filled"
              class="apply"
              type="button"
              [disabled]="!from() || !to()"
              (click)="applyCustom()"
            >
              {{ t('ranges.apply') }}
            </button>
          </div>
        </div>
      </ng-template>
    </ng-container>
  `,
})
export class RangePicker {
  private readonly fmt = inject(Formatter);
  private readonly i18n = inject(TranslocoService);

  readonly range = model.required<DateRange>();
  readonly presets = input<readonly RangePreset[]>(RANGE_PRESETS);

  protected readonly positions = BELOW;
  protected readonly open = signal(false);
  protected readonly from = signal<IsoDate | null>(null);
  protected readonly to = signal<IsoDate | null>(null);

  protected readonly summary = computed(() => {
    const { from, to, preset } = this.range();
    return preset
      ? this.i18n.translate(`ranges.presets.${preset}`)
      : `${this.fmt.date(from)} – ${this.fmt.date(to)}`;
  });

  protected toggle(): void {
    this.from.set(this.range().from);
    this.to.set(this.range().to);
    this.open.update((open) => !open);
  }

  protected choose(preset: RangePreset): void {
    this.range.set(presetRange(preset));
    this.open.set(false);
  }

  protected applyCustom(): void {
    const from = this.from();
    const to = this.to();
    if (!from || !to) return;
    this.range.set(customRange(from, to));
    this.open.set(false);
  }
}
