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
import { NetWorthReport as NetWorth } from '../../core/api/models';
import { ReportsApi, YieldReport } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { Series } from '../../shared/charts/options';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

/**
 * What there is, adding up every account, how it changed, and whether the money that is
 * invested earned more or less than leaving it at the interbank rate would have.
 */
@Component({
  selector: 'fcf-net-worth-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, LoadState],
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <section class="figures one-line">
          <div class="figure half">
            <span class="label">{{ t('reports.balanceNow') }}</span>
            <span class="value" [class.critical]="(latest()?.balance ?? 0) < 0">
              {{ fmt.tight(latest()?.balance) }}
            </span>
          </div>
          <div class="figure half">
            <span class="label">{{ t('reports.changeInPeriod') }}</span>
            <span class="value" [class.income]="r.change > 0" [class.critical]="r.change < 0">
              {{ fmt.tightSigned(r.change) }}
            </span>
          </div>
          @for (line of latest()?.byType ?? []; track line.type) {
            <div class="figure half">
              <span class="label">{{ t('accountTypes.' + line.type) }}</span>
              <span class="value" [class.critical]="line.balance < 0">{{
                fmt.money(line.balance)
              }}</span>
            </div>
          }
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.balanceOverTime')" />
      }

      @if (yields.value(); as y) {
        @if (y.accounts.length > 0) {
          <h2>{{ t('reports.yieldTitle') }}</h2>
          <div class="table-scroll">
            <table class="data">
              <thead>
                <tr>
                  <th>{{ t('common.year') }}</th>
                  <th class="end">{{ t('reports.averageInvested') }}</th>
                  <th class="end">{{ t('reports.earned') }}</th>
                  <th class="end">{{ t('reports.yieldRate') }}</th>
                </tr>
              </thead>
              <tbody>
                @for (row of y.years; track row.year) {
                  <tr>
                    <td>
                      {{ row.year }}
                      @if (row.months < 12) {
                        <span class="note beyond-phone">{{
                          t('reports.monthsOnly', { count: row.months })
                        }}</span>
                      }
                    </td>
                    <td class="end num">{{ fmt.tight(row.averageBalance) }}</td>
                    <td class="end num" [class.critical]="row.yield < 0">
                      {{ fmt.tightSigned(row.yield) }}
                    </td>
                    <td class="end num">{{ fmt.rate(row.rate) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </div>
  `,
})
export class NetWorthReport {
  private readonly insights = inject(InsightsApi);
  private readonly reports = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<NetWorth>();
  protected readonly yields = new Loadable<YieldReport>();

  protected readonly latest = computed(() => this.data.value()?.months.at(-1) ?? null);

  /**
   * The balance is the line. The columns under it are what came in and what went out each
   * month, which is why the line moved. All of it is money, so it shares one axis.
   */
  protected readonly chart = computed(() => {
    const months = this.data.value()?.months ?? [];
    const lines: Series[] = [
      {
        name: this.translator.text('reports.balance'),
        values: months.map((month) => month.balance),
        color: 2,
      },
    ];
    return this.charts.overMonths(
      months,
      [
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
      ],
      lines,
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
    void this.data.load(() => this.insights.netWorth(from, to));
    void this.yields.load(() => this.reports.yield(from, to));
  }
}
