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
import { Commitments } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

/** What is already promised for the months ahead: installments, fixed bills and one-off entries. */
@Component({
  selector: 'fcf-commitments-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, LoadState],
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <section class="figures one-line">
          <div class="figure half">
            <span class="label">{{ t('reports.committed') }}</span>
            <span class="value">{{ fmt.tight(r.expense) }}</span>
            @if (r.installmentsRemaining > 0) {
              <span class="note keep num">{{
                r.installmentsRemaining === r.expense
                  ? t('reports.allInstallments')
                  : t('reports.inInstallments', { value: fmt.tight(r.installmentsRemaining) })
              }}</span>
            }
          </div>
          <div class="figure half">
            <span class="label">{{ t('reports.expectedIncome') }}</span>
            <span class="value income">{{ fmt.tight(r.income) }}</span>
          </div>
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.commitments')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.month') }}</th>
                <th class="end">{{ t('reports.expectedIncome') }}</th>
                <th class="end phone-only">{{ t('entries.expense') }}</th>
                <th class="end beyond-phone">{{ t('reports.installments') }}</th>
                <th class="end beyond-phone">{{ t('reports.fixed') }}</th>
                <th class="end beyond-phone">{{ t('reports.oneOff') }}</th>
                <th class="end">{{ t('reports.whatIsLeft') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (row of r.months; track row.year * 100 + row.month) {
                <tr>
                  <td>{{ fmt.monthCell(row) }}</td>
                  <td class="end num">{{ fmt.tight(row.income) }}</td>
                  <td class="end num phone-only">
                    {{ fmt.tight(row.installments + row.fixed + row.oneOff) }}
                  </td>
                  <td class="end num beyond-phone">{{ fmt.tight(row.installments) }}</td>
                  <td class="end num beyond-phone">{{ fmt.tight(row.fixed) }}</td>
                  <td class="end num beyond-phone">{{ fmt.tight(row.oneOff) }}</td>
                  <td class="end num" [class.critical]="row.net < 0">
                    {{ fmt.tightSigned(row.net) }}
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class CommitmentsReport {
  private readonly api = inject(InsightsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  /** The months to look at: those the period touches. */
  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Commitments>();

  protected readonly chart = computed(() => {
    const months = this.data.value()?.months ?? [];
    const stacked = (key: 'installments' | 'fixed' | 'oneOff', color: number) => ({
      name: this.translator.text(`reports.${key}`),
      values: months.map((month) => month[key]),
      color,
      stack: 'out',
    });
    return this.charts.overMonths(
      months,
      [stacked('installments', 1), stacked('fixed', 2), stacked('oneOff', 3)],
      [
        {
          name: this.translator.text('reports.expectedIncome'),
          values: months.map((month) => month.income),
          color: 0,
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
    void this.data.load(() => this.api.commitments(from, to));
  }
}
