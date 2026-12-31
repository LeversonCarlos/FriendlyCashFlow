import {
  Directive,
  booleanAttribute,
  computed,
  effect,
  inject,
  input,
  model,
  signal,
  viewChild,
} from '@angular/core';
import { ControlValueAccessor, NgControl } from '@angular/forms';
import { ErrorStateMatcher } from '@angular/material/core';
import { MatInput } from '@angular/material/input';

@Directive()
export abstract class SignalControl<T> implements ControlValueAccessor {
  private readonly control = inject(NgControl, { self: true, optional: true });
  private readonly box = viewChild(MatInput);
  private readonly disabledByForm = signal(false);

  private changed: (value: T | null) => void = () => undefined;
  private touched: () => void = () => undefined;

  readonly value = model<T | null>(null);
  readonly label = input('');
  readonly required = input(false, { transform: booleanAttribute });
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly error = input<string | null>(null);

  protected readonly isDisabled = computed(() => this.disabled() || this.disabledByForm());

  protected readonly errors: ErrorStateMatcher = {
    isErrorState: () => !!this.error() || (!!this.control?.invalid && !!this.control.touched),
  };

  constructor() {
    if (this.control) this.control.valueAccessor = this;

    // Material only refreshes the error state of fields with an NgControl.
    effect(() => {
      this.error();
      this.box()?.updateErrorState();
    });
  }

  writeValue(value: T | null): void {
    this.value.set(value ?? null);
  }

  registerOnChange(listener: (value: T | null) => void): void {
    this.changed = listener;
  }

  registerOnTouched(listener: () => void): void {
    this.touched = listener;
  }

  setDisabledState(disabled: boolean): void {
    this.disabledByForm.set(disabled);
  }

  protected commit(value: T | null): void {
    this.value.set(value);
    this.changed(value);
  }

  protected markTouched(): void {
    this.touched();
  }
}
