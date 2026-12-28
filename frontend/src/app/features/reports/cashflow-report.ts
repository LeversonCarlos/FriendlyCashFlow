import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  untracked,
} from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { CashflowReport as Cashflow } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

/** How much came in, went out and was left in each month of the period. */
@Component({
  selector: 'fcf-cashflow-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, LoadState],
  styles: `
    tr.opening td {
      color: var(--fcf-ink-soft);
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <section class="figures">
          <div class="figure">
            <span class="label">{{ t('entries.income') }}</span>
            <span class="value">{{ fmt.money(r.income) }}</span>
            <span class="note">{{
              t('reports.perMonth', { value: fmt.money(r.averageIncome) })
            }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('entries.expense') }}</span>
            <span class="value">{{ fmt.money(r.expense) }}</span>
            <span class="note">{{
              t('reports.perMonth', { value: fmt.money(r.averageExpense) })
            }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.net') }}</span>
            <span class="value" [class.income]="r.net > 0" [class.critical]="r.net < 0">{{
              fmt.signed(r.net)
            }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.savingsRate') }}</span>
            <span class="value">{{ fmt.percent(r.savingsRate) }}</span>
            <span class="note">{{ t('reports.savingsRateNote') }}</span>
          </div>
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.cashflow')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.month') }}</th>
                <th class="end">{{ t('entries.income') }}</th>
                <th class="end">{{ t('entries.expense') }}</th>
                <th class="end">{{ t('reports.net') }}</th>
                <th class="end">{{ t('reports.accumulated') }}</th>
                <th class="end">{{ t('reports.balance') }}</th>
              </tr>
            </thead>
            <tbody>
              <!-- What there was before the first month: where the balance of the period starts. -->
              <tr class="opening">
                <td colspan="5">{{ t('reports.openingBalance') }}</td>
                <td class="end num" [class.critical]="r.openingBalance < 0">
                  {{ fmt.money(r.openingBalance) }}
                </td>
              </tr>
              @for (row of r.months; track row.year * 100 + row.month) {
                <tr>
                  <td>{{ fmt.month(row) }}</td>
                  <td class="end num">{{ fmt.money(row.income) }}</td>
                  <td class="end num">{{ fmt.money(row.expense) }}</td>
                  <td class="end num" [class.critical]="row.net < 0">{{ fmt.signed(row.net) }}</td>
                  <td class="end num" [class.critical]="row.accumulated < 0">
                    {{ fmt.signed(row.accumulated) }}
                  </td>
                  <td class="end num" [class.critical]="row.balance < 0">
                    {{ fmt.money(row.balance) }}
                  </td>
                </tr>
              }
            </tbody>
            <tfoot>
              <tr>
                <td>{{ t('common.total') }}</td>
                <td class="end num">{{ fmt.money(r.income) }}</td>
                <td class="end num">{{ fmt.money(r.expense) }}</td>
                <td class="end num">{{ fmt.signed(r.net) }}</td>
                <td></td>
                <td></td>
              </tr>
            </tfoot>
          </table>
        </div>
      }
    </div>
  `,
})
export class CashflowReport {
  private readonly api = inject(InsightsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Cashflow>();

  protected readonly chart = computed(() => {
    const months = this.data.value()?.months ?? [];
    return this.charts.overMonths(months, [
      {
        name: this.translator.text('entries.income'),
        values: months.map((month) => month.income),
        color: 0,
      },
      {
        name: this.translator.text('entries.expense'),
        values: months.map((month) => month.expense),
        color: 1,
      },
    ]);
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    void this.data.load(() => this.api.cashflow(from, to));
  }
}
