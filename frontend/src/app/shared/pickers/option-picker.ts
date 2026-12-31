import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  booleanAttribute,
  computed,
  effect,
  input,
  model,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { ErrorStateMatcher } from '@angular/material/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInput, MatInputModule } from '@angular/material/input';
import { TranslocoDirective } from '@jsverse/transloco';
import { Icon } from '../icon';
import { PickerOption, fold, matching } from './option';

@Component({
  selector: 'fcf-option-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.compact-field]': 'compact()' },
  imports: [
    MatAutocompleteModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoDirective,
    Icon,
  ],
  styles: `
    :host {
      display: block;
    }
    .option {
      display: flex;
      align-items: center;
      gap: 10px;
      width: 100%;
    }
    .text {
      flex: 1;
      min-width: 0;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .hint {
      color: var(--fcf-ink-soft);
      font-size: 0.86rem;
      font-variant-numeric: tabular-nums;
    }
    input {
      text-overflow: ellipsis;
    }
    fcf-icon[matIconPrefix] {
      margin: 0 8px 0 12px;
      color: var(--fcf-ink-soft);
    }
    .chevron {
      margin: 0 12px 0 4px;
      color: var(--fcf-ink-faint);
      pointer-events: none;
    }
  `,
  template: `
    <mat-form-field *transloco="let t">
      @if (!compact()) {
        <mat-label>{{ label() }}</mat-label>
      }
      @if (selected()?.icon; as icon) {
        <fcf-icon matIconPrefix [name]="icon" [size]="18" />
      }
      <input
        #field
        matInput
        type="text"
        autocomplete="off"
        [required]="required()"
        [disabled]="disabled()"
        [placeholder]="compact() ? label() : placeholder()"
        [attr.aria-label]="compact() ? label() : null"
        [matAutocomplete]="panel"
        [errorStateMatcher]="errors()"
        (input)="typed.set(field.value)"
        (focus)="field.select()"
        (blur)="touched.emit()"
      />
      @if (clearable() && value() !== null && !disabled()) {
        <button
          matIconButton
          matIconSuffix
          type="button"
          [attr.aria-label]="t('pickers.clear')"
          (click)="choose(null); $event.stopPropagation()"
        >
          <fcf-icon name="close" [size]="16" />
        </button>
      } @else {
        <fcf-icon matIconSuffix class="chevron" name="chevron-down" [size]="14" />
      }
      <mat-autocomplete
        #panel
        autoActiveFirstOption
        hideSingleSelectionIndicator
        [displayWith]="textOf"
        (optionSelected)="choose($event.option.value)"
        (closed)="settle()"
      >
        @for (group of groups(); track group.label) {
          @if (group.label) {
            <mat-optgroup [label]="group.label">
              @for (option of group.options; track option.id) {
                <mat-option [value]="option">
                  <span class="option">
                    @if (option.icon; as icon) {
                      <fcf-icon [name]="icon" [size]="18" />
                    }
                    <span class="text">{{ option.text }}</span>
                    @if (option.hint) {
                      <span class="hint">{{ option.hint }}</span>
                    }
                  </span>
                </mat-option>
              }
            </mat-optgroup>
          } @else {
            @for (option of group.options; track option.id) {
              <mat-option [value]="option">
                <span class="option">
                  @if (option.icon; as icon) {
                    <fcf-icon [name]="icon" [size]="18" />
                  }
                  <span class="text">{{ option.text }}</span>
                  @if (option.hint) {
                    <span class="hint">{{ option.hint }}</span>
                  }
                </span>
              </mat-option>
            }
          }
        } @empty {
          <mat-option disabled>{{ t('pickers.nothingFound') }}</mat-option>
        }
      </mat-autocomplete>
      @if (error(); as message) {
        <mat-hint class="critical">{{ message }}</mat-hint>
      }
    </mat-form-field>
  `,
})
export class OptionPicker {
  readonly options = input.required<PickerOption[]>();
  readonly value = model<number | null>(null);
  readonly label = input('');
  readonly placeholder = input('');
  readonly required = input(false);
  readonly disabled = input(false);
  readonly clearable = input(false, { transform: booleanAttribute });
  readonly compact = input(false, { transform: booleanAttribute });
  readonly errors = input<ErrorStateMatcher>({ isErrorState: () => false });
  readonly error = input<string | null>(null);

  readonly picked = output<number | null>();
  readonly touched = output<void>();

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
  private readonly control = viewChild(MatInput);
  protected readonly typed = signal('');

  protected readonly selected = computed(
    () => this.options().find((option) => option.id === this.value()) ?? null,
  );

  protected readonly groups = computed(() => {
    const typed = this.typed();
    const untouched = fold(typed) === fold(this.selected()?.text ?? '');
    return matching(this.options(), untouched ? '' : typed);
  });

  protected readonly textOf = (option: PickerOption | null) => option?.text ?? '';

  constructor() {
    effect(() => {
      this.control();
      const text = this.selected()?.text ?? '';
      untracked(() => this.show(text));
    });

    // Material only refreshes the error state of fields with an NgControl.
    effect(() => {
      this.error();
      this.control()?.updateErrorState();
    });
  }

  protected choose(option: PickerOption | null): void {
    this.value.set(option?.id ?? null);
    this.show(option?.text ?? '');
    this.picked.emit(option?.id ?? null);
  }

  protected settle(): void {
    if (this.field()?.nativeElement.value.trim() === '' && this.clearable()) {
      if (this.value() !== null) this.choose(null);
    } else {
      this.show(this.selected()?.text ?? '');
    }
  }

  /** Through Material's input: written to the element, the label would stay over the value. */
  private show(text: string): void {
    const control = this.control();
    if (control) control.value = text;
    this.typed.set(text);
  }
}
