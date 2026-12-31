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

/** What is already scheduled for the months ahead: what comes in, what goes out and what is left. */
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
            <span class="label">{{ t('reports.expectedIncome') }}</span>
            <span class="value income">{{ fmt.tight(r.income) }}</span>
          </div>
          <div class="figure half">
            <span class="label">{{ t('reports.expectedExpense') }}</span>
            <span class="value">{{ fmt.tight(r.expense) }}</span>
          </div>
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.commitments')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.month') }}</th>
                <th class="end">{{ t('reports.expectedIncome') }}</th>
                <th class="end">{{ t('reports.expectedExpense') }}</th>
                <th class="end">{{ t('reports.whatIsLeft') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (row of r.months; track row.year * 100 + row.month) {
                <tr>
                  <td class="month">{{ fmt.monthCell(row) }}</td>
                  <td class="end num">{{ fmt.tight(row.income) }}</td>
                  <td class="end num">{{ fmt.tight(row.expense) }}</td>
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
    const of = (key: 'income' | 'expense', name: string, color: number) => ({
      name: this.translator.text(name),
      values: months.map((month) => month[key]),
      color,
    });
    return this.charts.overMonths(months, [
      of('income', 'reports.expectedIncome', 0),
      of('expense', 'reports.expectedExpense', 1),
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
    void this.data.load(() => this.api.commitments(from, to));
  }
}
