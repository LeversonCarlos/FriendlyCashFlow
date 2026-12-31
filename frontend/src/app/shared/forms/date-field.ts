import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  MatDatepicker,
  MatDatepickerInput,
  MatDatepickerToggle,
  MatDatepickerToggleIcon,
} from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { IsoDate } from '../../core/api/models';
import { fromIso, toIso } from '../../core/format/dates';
import { Icon } from '../icon';
import { SignalControl } from './signal-control';

@Component({
  selector: 'fcf-date-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatDatepicker,
    MatDatepickerInput,
    MatDatepickerToggle,
    MatDatepickerToggleIcon,
    MatFormFieldModule,
    MatInputModule,
    Icon,
  ],
  styles: `
    :host {
      display: block;
    }
    mat-datepicker-toggle {
      --mat-icon-button-state-layer-size: 36px;
      margin: 0 2px 0 4px;
      color: var(--fcf-ink-soft);
    }
  `,
  template: `
    <mat-form-field>
      <mat-label>{{ label() }}</mat-label>
      <mat-datepicker-toggle matIconPrefix [for]="calendar">
        <fcf-icon matDatepickerToggleIcon name="calendar" [size]="18" />
      </mat-datepicker-toggle>
      <input
        matInput
        autocomplete="off"
        [matDatepicker]="calendar"
        [value]="date()"
        [min]="minDate()"
        [max]="maxDate()"
        [required]="required()"
        [disabled]="isDisabled()"
        [errorStateMatcher]="errors"
        (dateChange)="commit($event.value ? iso($event.value) : null)"
        (blur)="markTouched()"
      />
      <mat-datepicker #calendar />
      @if (error(); as message) {
        <mat-hint class="critical">{{ message }}</mat-hint>
      }
    </mat-form-field>
  `,
})
export class DateField extends SignalControl<IsoDate> {
  readonly min = input<IsoDate | null>(null);
  readonly max = input<IsoDate | null>(null);

  protected readonly date = computed(() => this.asDate(this.value()));
  protected readonly minDate = computed(() => this.asDate(this.min()));
  protected readonly maxDate = computed(() => this.asDate(this.max()));
  protected readonly iso = toIso;

  private asDate(value: IsoDate | null): Date | null {
    return value ? fromIso(value) : null;
  }
}
