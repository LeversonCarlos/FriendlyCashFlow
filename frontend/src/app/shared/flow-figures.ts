import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  inject,
  input,
} from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { Formatter } from '../core/format/formatter';
import { roundCents } from '../core/format/money';
import { Translator } from '../core/translator';

@Component({
  selector: 'fcf-flow-figures',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective],
  host: {
    class: 'screen-strip figures one-line',
    role: 'group',
    '[attr.aria-label]': "translator.text('entries.summary')",
  },
  template: `
    <ng-container *transloco="let t">
      <div class="figure">
        <span class="label">{{ t('entries.income') }}</span>
        <span class="value num">{{ money(income()) }}</span>
        <span class="note num">{{ incomeNote() }}</span>
      </div>
      <div class="figure">
        <span class="label">{{ t('entries.expense') }}</span>
        <span class="value num">{{ money(expense()) }}</span>
        <span class="note num">{{ expenseNote() }}</span>
      </div>
      <div class="figure">
        <span class="label">{{
          t(period() ? 'entries.periodResult' : 'entries.monthResult')
        }}</span>
        <span class="value num" [class.critical]="result() < 0">{{
          period() ? fmt.tightSigned(result()) : fmt.signed(result())
        }}</span>
      </div>
    </ng-container>
  `,
})
export class FlowFigures {
  protected readonly fmt = inject(Formatter);
  protected readonly translator = inject(Translator);

  readonly income = input.required<number>();
  readonly expense = input.required<number>();
  readonly pendingIncome = input(0);
  readonly pendingExpense = input(0);
  readonly period = input(false, { transform: booleanAttribute });

  protected readonly result = computed(() => roundCents(this.income() - this.expense()));
  protected readonly incomeNote = computed(() =>
    this.note(this.income(), this.pendingIncome(), {
      settled: 'entries.allReceived',
      open: 'entries.allToReceive',
      part: 'entries.toReceive',
    }),
  );
  protected readonly expenseNote = computed(() =>
    this.note(this.expense(), this.pendingExpense(), {
      settled: 'entries.allPaid',
      open: 'entries.allToPay',
      part: 'entries.toPay',
    }),
  );

  private note(
    total: number,
    pending: number,
    keys: { settled: string; open: string; part: string },
  ): string {
    if (!pending) return this.translator.text(keys.settled);
    if (pending >= total) return this.translator.text(keys.open);
    return this.translator.text(keys.part, { value: this.fmt.money(pending) });
  }

  protected money(value: number): string {
    return this.period() ? this.fmt.tight(value) : this.fmt.money(value);
  }
}
