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
import { InsightsApi } from '../../core/api/insights.api';
import { Commitments } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

const HORIZONS = [6, 12, 24];

/** What is already promised for the months ahead: installments, fixed bills and one-off entries. */
@Component({
  selector: 'fcf-commitments-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, LoadState],
  template: `
    <div class="report" *transloco="let t">
      <div class="controls">
        <span class="note">{{ t('reports.horizon') }}</span>
        <div class="segmented" role="group" [attr.aria-label]="t('reports.horizon')">
          @for (option of horizons; track option) {
            <button
              type="button"
              [attr.aria-pressed]="horizon() === option"
              (click)="horizon.set(option)"
            >
              {{ t('reports.nextMonths', { count: option }) }}
            </button>
          }
        </div>
      </div>

      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <section class="figures">
          <div class="figure">
            <span class="label">{{ t('reports.committed') }}</span>
            <span class="value">{{ fmt.money(r.expense) }}</span>
            <span class="note">{{ t('reports.committedNote') }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.installmentsLeft') }}</span>
            <span class="value">{{ fmt.money(r.installmentsRemaining) }}</span>
            <span class="note">{{ t('reports.installmentsLeftNote') }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.expectedIncome') }}</span>
            <span class="value income">{{ fmt.money(r.income) }}</span>
          </div>
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.commitments')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.month') }}</th>
                <th class="end">{{ t('reports.expectedIncome') }}</th>
                <th class="end">{{ t('reports.installments') }}</th>
                <th class="end">{{ t('reports.fixed') }}</th>
                <th class="end">{{ t('reports.oneOff') }}</th>
                <th class="end">{{ t('reports.whatIsLeft') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (row of r.months; track row.year * 100 + row.month) {
                <tr>
                  <td>{{ fmt.month(row) }}</td>
                  <td class="end num">{{ fmt.money(row.income) }}</td>
                  <td class="end num">{{ fmt.money(row.installments) }}</td>
                  <td class="end num">{{ fmt.money(row.fixed) }}</td>
                  <td class="end num">{{ fmt.money(row.oneOff) }}</td>
                  <td class="end num" [class.critical]="row.net < 0">{{ fmt.signed(row.net) }}</td>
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

  protected readonly horizons = HORIZONS;
  protected readonly horizon = signal(12);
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
      this.horizon();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const months = this.horizon();
    void this.data.load(() => this.api.commitments(months));
  }
}
