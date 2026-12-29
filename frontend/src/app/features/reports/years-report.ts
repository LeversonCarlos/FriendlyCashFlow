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
import { ReportsApi, YearsReport as Years } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { LoadState } from '../../shared/load-state';
import { CategoryYears } from './category-years';
import { ReportCharts } from './report-charts';

/** Year against year, in the money that was received and paid, and one category followed below. */
@Component({
  selector: 'fcf-years-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, CategoryYears, Chart, LoadState],
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value()) {
        <fcf-chart [options]="chart()" [label]="t('reports.tabs.years')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.year') }}</th>
                <th class="end">{{ t('entries.income') }}</th>
                <th class="end">{{ t('entries.expense') }}</th>
                <th class="end">{{ t('reports.net') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.year) {
                <tr>
                  <td>
                    {{ row.year }}
                    @if (row.months < 12) {
                      <span class="note beyond-phone">{{
                        t('reports.monthsOnly', { count: row.months })
                      }}</span>
                    }
                  </td>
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

        <fcf-category-years [range]="range()" />
      }
    </div>
  `,
})
export class YearsReport {
  private readonly api = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Years>();
  protected readonly rows = computed(() => this.data.value()?.years ?? []);

  protected readonly chart = computed(() => {
    const rows = this.rows();
    return this.charts.over(
      rows.map((row) => String(row.year)),
      [
        {
          name: this.translator.text('entries.income'),
          values: rows.map((row) => row.income),
          color: 0,
        },
        {
          name: this.translator.text('entries.expense'),
          values: rows.map((row) => row.expense),
          color: 1,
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
    void this.data.load(() => this.api.years(from, to));
  }
}
