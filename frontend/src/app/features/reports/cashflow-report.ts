import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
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
import { Grouping, GroupingPicker, amountIn, groupingOf, medianIn, slotsOf } from './grouping';
import { ReportCharts } from './report-charts';
import { ReportFigures } from './report-figures';

/**
 * How much came in, went out and was left, and the balance that made: month by month, or, over
 * a long period, by year and by month of the year.
 */
@Component({
  selector: 'fcf-cashflow-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, GroupingPicker, LoadState, ReportFigures],
  styles: `
    tr.opening td {
      color: var(--fcf-ink-soft);
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <fcf-grouping [range]="range()" [value]="grouping()" (chosen)="chosen.set($event)" />
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <ng-template fcfReportFigures>
          <section class="screen-strip figures one-line">
            <div class="figure">
              <span class="label">{{ t('entries.income') }}</span>
              <span class="value">{{ fmt.tight(r.income) }}</span>
              <span class="note">{{
                t('reports.perMonth', { value: fmt.money(r.averageIncome) })
              }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('entries.expense') }}</span>
              <span class="value">{{ fmt.tight(r.expense) }}</span>
              <span class="note">{{
                t('reports.perMonth', { value: fmt.money(r.averageExpense) })
              }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('reports.net') }}</span>
              <span class="value num" [class.critical]="r.net < 0">{{
                fmt.tightSigned(r.net)
              }}</span>
            </div>
          </section>
        </ng-template>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.cashflow')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t(grouping() === 'year' ? 'common.year' : 'common.month') }}</th>
                <th class="end">{{ t('entries.income') }}</th>
                <th class="end">{{ t('entries.expense') }}</th>
                <th class="end">{{ t('reports.net') }}</th>
                @if (averaged()) {
                  <th class="end beyond-phone">{{ t('reports.medianExpense') }}</th>
                } @else {
                  <th class="end beyond-phone">{{ t('reports.forecastBalance') }}</th>
                }
              </tr>
            </thead>
            <tbody>
              @if (!averaged()) {
                <!-- What there was before the first month: where the balance of the period starts. -->
                <tr class="opening beyond-phone">
                  <td colspan="4">{{ t('reports.openingBalance') }}</td>
                  <td class="end num" [class.critical]="r.openingBalance < 0">
                    {{ fmt.tight(r.openingBalance) }}
                  </td>
                </tr>
              }
              @for (row of rows(); track row.key) {
                <tr>
                  <td>{{ row.name }}</td>
                  <td class="end num">{{ fmt.tight(row.income) }}</td>
                  <td class="end num">{{ fmt.tight(row.expense) }}</td>
                  <td class="end num" [class.critical]="row.net < 0">
                    {{ fmt.tightSigned(row.net) }}
                  </td>
                  @if (averaged()) {
                    <td class="end num muted beyond-phone">{{ fmt.tight(row.medianExpense) }}</td>
                  } @else {
                    <td class="end num beyond-phone" [class.critical]="row.balance < 0">
                      {{ fmt.tight(row.balance) }}
                    </td>
                  }
                </tr>
              }
            </tbody>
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
  /** The grouping the person asked for, kept from one report to the other. */
  readonly chosen = model<Grouping | null>(null);
  protected readonly grouping = computed(() => groupingOf(this.range(), this.chosen()));
  protected readonly averaged = computed(() => this.grouping() === 'monthOfYear');
  protected readonly data = new Loadable<Cashflow>();

  protected readonly rows = computed(() => {
    const report = this.data.value();
    if (!report) return [];
    const { months } = report;
    const grouping = this.grouping();
    const incomes = months.map((month) => month.income);
    const expenses = months.map((month) => month.expense);
    const average = { from: report.averageFrom, to: report.averageTo };
    return slotsOf(months, grouping, average).map((slot) => {
      const income = amountIn(slot, incomes, grouping);
      const expense = amountIn(slot, expenses, grouping);
      return {
        key: slot.key,
        name: this.charts.nameOf(slot),
        short: this.charts.shortNameOf(slot, months),
        income,
        expense,
        net: income - expense,
        balance: months[slot.at[slot.at.length - 1]].balance,
        medianExpense: medianIn(slot, expenses),
      };
    });
  });

  protected readonly chart = computed(() => {
    const rows = this.rows();
    return this.charts.over(
      rows.map((row) => row.short),
      [
        {
          name: this.translator.text('entries.income'),
          values: rows.map((row) => row.income),
          color: 'flowIn',
        },
        {
          name: this.translator.text('entries.expense'),
          values: rows.map((row) => row.expense),
          color: 'flowOut',
        },
      ],
      this.averaged()
        ? []
        : [
            {
              name: this.translator.text('reports.forecastBalance'),
              values: rows.map((row) => row.balance),
              color: 'ink',
            },
          ],
    );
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
