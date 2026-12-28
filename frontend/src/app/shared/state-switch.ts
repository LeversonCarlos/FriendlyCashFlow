import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';

/**
 * Whether a line is settled: paid, received, checked against the statement of the bank. It is a
 * switch so that it is never taken for the box that picks lines, which is the square one.
 *
 * It shows what is recorded and only asks for the change: it moves when the answer comes back.
 */
@Component({
  selector: 'fcf-state-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatSlideToggleModule, MatTooltipModule],
  template: `
    <mat-slide-toggle
      class="compact"
      hideIcon
      [checked]="on()"
      [disabled]="disabled()"
      [aria-label]="about() ? label() + ': ' + about() : label()"
      [matTooltip]="label()"
      (change)="$event.source.checked = on(); toggled.emit()"
    />
  `,
  styles: `
    :host {
      display: inline-flex;
    }
  `,
})
export class StateSwitch {
  readonly on = input.required<boolean>();
  readonly disabled = input(false);
  /** What a click does, in words: "Marcar como pago". */
  readonly label = input.required<string>();
  /** What the line is, for whoever does not see it. */
  readonly about = input<string | null>(null);

  readonly toggled = output<void>();
}
