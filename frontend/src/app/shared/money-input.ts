import { Directive, ElementRef, forwardRef, inject } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { Formatter } from '../core/format/formatter';
import { parseAmount } from '../core/format/money';

@Directive({
  selector: 'input[fcfMoney]',
  host: {
    inputmode: 'decimal',
    autocomplete: 'off',
    '(input)': 'typed()',
    '(blur)': 'left()',
    '(focus)': 'field.select()',
  },
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => MoneyInput), multi: true },
  ],
})
export class MoneyInput implements ControlValueAccessor {
  private readonly formatter = inject(Formatter);
  protected readonly field = inject<ElementRef<HTMLInputElement>>(ElementRef).nativeElement;

  private changed: (value: number | null) => void = () => undefined;
  private touched: () => void = () => undefined;

  writeValue(value: number | null): void {
    this.field.value = this.formatter.amount(value);
  }

  registerOnChange(listener: (value: number | null) => void): void {
    this.changed = listener;
  }

  registerOnTouched(listener: () => void): void {
    this.touched = listener;
  }

  setDisabledState(disabled: boolean): void {
    this.field.disabled = disabled;
  }

  protected typed(): void {
    this.changed(parseAmount(this.field.value));
  }

  protected left(): void {
    this.field.value = this.formatter.amount(parseAmount(this.field.value));
    this.touched();
  }
}
