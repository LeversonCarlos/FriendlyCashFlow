import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { EntryType } from '../../core/api/models';
import { RecurringReport as Recurring, ReportsApi } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { LoadState } from '../../shared/load-state';

const MONTHS = 12;
/** Showing up in ten of the last twelve months is what makes a cost "fixed" here. */
const MIN_MONTHS = 10;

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
        <p class="note">
          {{
            t('reports.recurringNote', {
              min: r.minMonths,
              months: r.months,
              from: fmt.date(r.from),
              to: fmt.date(r.to),
            })
          }}
        </p>

        <section class="figures">
          <div class="figure">
            <span class="label">{{ t('reports.fixedCosts') }}</span>
            <span class="value">{{ fmt.money(r.monthlyExpense) }}</span>
            <span class="note">{{ t('reports.everyMonth') }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.steadyIncome') }}</span>
            <span class="value income">{{ fmt.money(r.monthlyIncome) }}</span>
            <span class="note">{{ t('reports.everyMonth') }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.freeToDecide') }}</span>
            <span class="value" [class.critical]="r.monthlyIncome - r.monthlyExpense < 0">
              {{ fmt.signed(r.monthlyIncome - r.monthlyExpense) }}
            </span>
            <span class="note">
              @if (r.monthlyIncome > 0) {
                {{
                  t('reports.fixedShare', {
                    share: fmt.percent(r.monthlyExpense / r.monthlyIncome),
                  })
                }}
              }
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
                <th>{{ t('entries.category') }}</th>
                <th>{{ t('reports.monthsPresent') }}</th>
                <th class="end">{{ t('reports.monthlyAverage') }}</th>
                <th class="end">{{ t('reports.lastValue') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (item of items(); track item.text + item.categoryId) {
                <tr>
                  <td>{{ item.text }}</td>
                  <td class="muted">{{ item.categoryText }}</td>
                  <td>
                    <span class="presence" aria-hidden="true">
                      @for (mark of marks; track mark) {
                        <i [class.on]="mark < item.monthsPresent"></i>
                      }
                    </span>
                    <span class="note num"> {{ item.monthsPresent }}/{{ r.months }}</span>
                  </td>
                  <td class="end num">{{ fmt.money(item.monthlyAverage) }}</td>
                  <td class="end num muted">
                    {{ fmt.money(item.lastValue) }}, {{ fmt.date(item.lastDate) }}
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
  protected readonly marks = Array.from({ length: MONTHS }, (_, index) => index);
  protected readonly items = computed(() =>
    (this.data.value()?.items ?? []).filter((item) => item.type === this.type()),
  );

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    void this.data.load(() => this.api.recurring(MONTHS, MIN_MONTHS));
  }
}
