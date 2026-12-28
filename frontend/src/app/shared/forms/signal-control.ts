import { Directive, booleanAttribute, computed, inject, input, model, signal } from '@angular/core';
import { ControlValueAccessor, NgControl } from '@angular/forms';
import { ErrorStateMatcher } from '@angular/material/core';

/**
 * The part every field of the application shares: it holds a value as a signal, works with
 * `formControlName` as well as with `[(value)]`, and knows when to show itself as invalid.
 */
@Directive()
export abstract class SignalControl<T> implements ControlValueAccessor {
  private readonly control = inject(NgControl, { self: true, optional: true });
  private readonly disabledByForm = signal(false);

  private changed: (value: T | null) => void = () => undefined;
  private touched: () => void = () => undefined;

  readonly value = model<T | null>(null);
  readonly label = input('');
  readonly required = input(false, { transform: booleanAttribute });
  readonly disabled = input(false, { transform: booleanAttribute });
  /** What is wrong with the value, when it comes from outside the form (an answer of the API). */
  readonly error = input<string | null>(null);

  protected readonly isDisabled = computed(() => this.disabled() || this.disabledByForm());

  /** Invalid only after the person has been through the field, as Material's own fields do. */
  protected readonly errors: ErrorStateMatcher = {
    isErrorState: () => !!this.error() || (!!this.control?.invalid && !!this.control.touched),
  };

  constructor() {
    if (this.control) this.control.valueAccessor = this;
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

  /** A choice made by the person, as opposed to a value written by the form. */
  protected commit(value: T | null): void {
    this.value.set(value);
    this.changed(value);
  }

  protected markTouched(): void {
    this.touched();
  }
}
