import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatMenuModule } from '@angular/material/menu';
import { TranslocoService } from '@jsverse/transloco';
import { Icon } from '../icon';

export interface Choice<T> {
  value: T;
  text: string;
}

export function injectChoices(): <T>(pairs: readonly (readonly [T, string])[]) => Choice<T>[] {
  const i18n = inject(TranslocoService);
  const language = toSignal(i18n.langChanges$);
  const loaded = toSignal(i18n.events$);
  return (pairs) => {
    language();
    loaded();
    return pairs.map(([value, key]) => ({ value, text: i18n.translate(key) }));
  };
}

@Component({
  selector: 'fcf-choice',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatMenuModule, Icon],
  styles: `
    .bar-control {
      width: 100%;
    }
    .chevron,
    .tick {
      margin-left: auto;
    }
    .tick {
      color: var(--fcf-brand);

      &.off {
        visibility: hidden;
      }
    }
  `,
  template: `
    <button
      type="button"
      class="bar-control"
      [class.chosen]="filters() && narrowed()"
      [attr.aria-label]="label() + ': ' + current()"
      [matMenuTriggerFor]="menu"
    >
      <span>{{ current() }}</span>
      <fcf-icon class="chevron" name="chevron-down" [size]="14" />
    </button>

    <mat-menu #menu="matMenu">
      @for (option of options(); track option.value) {
        <button
          mat-menu-item
          type="button"
          role="menuitemradio"
          [attr.aria-checked]="option.value === value()"
          (click)="value.set(option.value)"
        >
          <span>{{ option.text }}</span>
          <fcf-icon class="tick" name="check" [size]="16" [class.off]="option.value !== value()" />
        </button>
      }
    </mat-menu>
  `,
})
export class ChoiceFilter<T> {
  readonly options = input.required<Choice<T>[]>();
  readonly value = model.required<T>();
  readonly label = input.required<string>();
  readonly filters = input(true);

  protected readonly current = computed(
    () => this.options().find((option) => option.value === this.value())?.text ?? '',
  );
  protected readonly narrowed = computed(() => this.options()[0]?.value !== this.value());
}
