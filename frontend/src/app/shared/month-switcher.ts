import { ChangeDetectionStrategy, Component, computed, inject, model } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { YearMonth, addMonths, currentMonth, sameMonth } from '../core/format/dates';
import { Formatter } from '../core/format/formatter';
import { Icon } from './icon';

/** Moves between months. The arrow keys work while it has focus. */
@Component({
  selector: 'fcf-month-switcher',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatTooltipModule, TranslocoDirective, Icon],
  host: { '(keydown.arrowLeft)': 'step(-1)', '(keydown.arrowRight)': 'step(1)' },
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: 2px;
    }
    .label {
      min-width: 11ch;
      white-space: nowrap;
      font-family: var(--fcf-font-display);
      font-size: 1.05rem;
      font-weight: 600;
      text-align: center;
    }
    .today {
      margin-left: 6px;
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
      <span class="label" aria-live="polite">{{ label() }}</span>
      <button
        matIconButton
        type="button"
        [attr.aria-label]="t('common.nextMonth')"
        (click)="step(1)"
      >
        <fcf-icon name="chevron-right" />
      </button>
      @if (!isCurrent()) {
        <button matButton class="today" type="button" (click)="month.set(now())">
          {{ t('common.thisMonth') }}
        </button>
      }
    </ng-container>
  `,
})
export class MonthSwitcher {
  private readonly formatter = inject(Formatter);

  readonly month = model.required<YearMonth>();

  protected readonly now = currentMonth;
  protected readonly label = computed(() => this.formatter.month(this.month()));
  protected readonly isCurrent = computed(() => sameMonth(this.month(), currentMonth()));

  protected step(amount: number): void {
    this.month.update((value) => addMonths(value, amount));
  }
}
