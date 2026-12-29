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
import { ReportsApi, SeasonalityReport as Seasonality } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

/**
 * What each month of the year usually costs. The median of the years on record is used, not
 * the average: one renovation in a March of long ago does not make every March expensive.
 */
@Component({
  selector: 'fcf-seasonality-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, LoadState],
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        @if (r.years < 3) {
          <p class="note">{{ t('reports.seasonalityFewYears', { count: r.years }) }}</p>
        }

        <section class="figures one-line">
          <div class="figure">
            <span class="label">{{ t('reports.dearestMonth') }}</span>
            <span class="value">{{ monthName(dearest().month) }}</span>
            <span class="note keep num">{{ fmt.tight(dearest().medianExpense) }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.lightestMonth') }}</span>
            <span class="value">{{ monthName(lightest().month) }}</span>
            <span class="note keep num">{{ fmt.tight(lightest().medianExpense) }}</span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.typicalMonth') }}</span>
            <span class="value">{{ fmt.tight(typical()) }}</span>
          </div>
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.seasonality')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.month') }}</th>
                <th class="end">{{ t('reports.usualIncome') }}</th>
                <th class="end">{{ t('reports.usualExpense') }}</th>
                <th class="end beyond-phone">{{ t('reports.lowest') }}</th>
                <th class="end beyond-phone">{{ t('reports.highest') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (row of r.months; track row.month) {
                <tr>
                  <td>{{ monthName(row.month) }}</td>
                  <td class="end num">{{ fmt.tight(row.medianIncome) }}</td>
                  <td class="end num">{{ fmt.tight(row.medianExpense) }}</td>
                  <td class="end num muted beyond-phone">{{ fmt.tight(row.minExpense) }}</td>
                  <td class="end num muted beyond-phone">{{ fmt.tight(row.maxExpense) }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class SeasonalityReport {
  private readonly api = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Seasonality>();

  private readonly months = computed(() => this.data.value()?.months ?? []);
  private readonly ranked = computed(() =>
    [...this.months()].sort((a, b) => b.medianExpense - a.medianExpense),
  );
  protected readonly dearest = computed(() => this.ranked()[0]);
  protected readonly lightest = computed(() => this.ranked().at(-1)!);
  /** The month in the middle of the twelve: what "a normal month" costs. */
  protected readonly typical = computed(() => {
    const ranked = this.ranked();
    if (ranked.length === 0) return 0;
    const middle = ranked.length / 2;
    return (
      (ranked[Math.floor(middle - 0.5)].medianExpense + ranked[Math.floor(middle)].medianExpense) /
      2
    );
  });

  protected readonly chart = computed(() =>
    this.charts.over(
      this.months().map((row) => this.fmt.monthShort({ year: 2000, month: row.month })),
      [
        {
          name: this.translator.text('reports.usualIncome'),
          values: this.months().map((row) => row.medianIncome),
          color: 0,
        },
        {
          name: this.translator.text('reports.usualExpense'),
          values: this.months().map((row) => row.medianExpense),
          color: 1,
        },
      ],
    ),
  );

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    void this.data.load(() => this.api.seasonality(from, to));
  }

  protected monthName(month: number): string {
    return this.fmt.monthName(month);
  }
}
