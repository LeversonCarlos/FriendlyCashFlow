import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { EntryType } from '../../core/api/models';
import { RecurringReport as Recurring, ReportsApi } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange, toWholeMonths, wholeMonths } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { LoadState } from '../../shared/load-state';

/** Showing up in ten of every twelve months of the period is what makes a cost "fixed" here. */
const STEADY = 10 / 12;
/** The shortest and the longest stretch of months the report can tell a habit from. */
const FEWEST = 3;
const MOST = 60;

/**
 * The floor of the budget: what comes back almost every month whether or not anyone decides
 * it. Found in what was actually recorded, so it also catches the bills never set to repeat.
 */
@Component({
  selector: 'fcf-recurring-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, LoadState],
  styles: `
    .presence {
      display: inline-flex;
      gap: 2px;
      vertical-align: middle;

      i {
        width: 5px;
        height: 12px;
        border-radius: 1px;
        background: var(--fcf-line-strong);
      }

      i.on {
        background: var(--fcf-series-1);
      }
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <section class="figures one-line">
          <div class="figure">
            <span class="label">{{ t('reports.fixedCosts') }}</span>
            <span class="value">{{ fmt.tight(r.monthlyExpense) }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.steadyIncome') }}</span>
            <span class="value income">{{ fmt.tight(r.monthlyIncome) }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.freeToDecide') }}</span>
            <span class="value" [class.critical]="r.monthlyIncome - r.monthlyExpense < 0">
              {{ fmt.tightSigned(r.monthlyIncome - r.monthlyExpense) }}
            </span>
          </div>
        </section>

        <div class="controls">
          <div class="segmented" role="group">
            <button
              type="button"
              [attr.aria-pressed]="type() === 'expense'"
              (click)="type.set('expense')"
            >
              {{ t('categories.expenses') }}
            </button>
            <button
              type="button"
              [attr.aria-pressed]="type() === 'income'"
              (click)="type.set('income')"
            >
              {{ t('categories.income') }}
            </button>
          </div>
        </div>

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('entries.description') }}</th>
                <th class="beyond-phone">{{ t('entries.category') }}</th>
                <th class="beyond-phone">{{ t('reports.monthsPresent') }}</th>
                <th class="end">{{ t('reports.monthlyAverage') }}</th>
                <th class="end beyond-phone">{{ t('reports.lastValue') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (item of items(); track item.text + item.categoryId) {
                <tr>
                  <td>
                    {{ item.text }}
                    <span class="note phone-only">{{ item.categoryText }}</span>
                  </td>
                  <td class="muted beyond-phone">{{ item.categoryText }}</td>
                  <td class="beyond-phone">
                    <span class="presence" aria-hidden="true">
                      @for (mark of marks(); track mark) {
                        <i [class.on]="mark < item.monthsPresent"></i>
                      }
                    </span>
                    <span class="note num"> {{ item.monthsPresent }}/{{ r.months }}</span>
                  </td>
                  <td class="end num">{{ fmt.tight(item.monthlyAverage) }}</td>
                  <td class="end num muted beyond-phone">
                    {{ fmt.tight(item.lastValue) }}, {{ fmt.date(item.lastDate) }}
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5" class="muted">{{ t('reports.nothingRecurring') }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class RecurringReport {
  private readonly api = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  protected readonly fmt = inject(Formatter);

  protected readonly data = new Loadable<Recurring>();
  protected readonly type = signal<EntryType>('expense');
  /** The months to look for habits in: those the period touches, up to its last one. */
  readonly range = input.required<DateRange>();
  private readonly months = computed(() =>
    Math.min(MOST, Math.max(FEWEST, wholeMonths(toWholeMonths(this.range())) ?? FEWEST)),
  );
  protected readonly marks = computed(() =>
    Array.from({ length: this.months() }, (_, index) => index),
  );
  protected readonly items = computed(() =>
    (this.data.value()?.items ?? []).filter((item) => item.type === this.type()),
  );

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const months = this.months();
    const steady = Math.max(1, Math.round(months * STEADY));
    void this.data.load(() => this.api.recurring(months, steady, this.range().to));
  }
}
