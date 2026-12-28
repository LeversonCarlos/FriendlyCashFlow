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
        <section class="figures">
          <div class="figure">
            <span class="label">{{ t('reports.balanceNow') }}</span>
            <span class="value" [class.critical]="(latest()?.balance ?? 0) < 0">
              {{ fmt.money(latest()?.balance) }}
            </span>
          </div>
          <div class="figure">
            <span class="label">{{ t('reports.changeInPeriod') }}</span>
            <span class="value" [class.income]="r.change > 0" [class.critical]="r.change < 0">
              {{ fmt.signed(r.change) }}
            </span>
          </div>
          @if (againstPrices(); as real) {
            <div class="figure">
              <span class="label">{{
                t('reports.againstPrices', { rate: fmt.rate(r.inflation) })
              }}</span>
              <span
                class="value"
                [class.income]="real.difference > 0"
                [class.critical]="real.difference < 0"
              >
                {{ fmt.signed(real.difference) }}
              </span>
            </div>
          }
          @for (line of latest()?.byType ?? []; track line.type) {
            <div class="figure">
              <span class="label">{{ t('accountTypes.' + line.type) }}</span>
              <span class="value" [class.critical]="line.balance < 0">{{
                fmt.money(line.balance)
              }}</span>
            </div>
          }
        </section>

        <fcf-chart [options]="chart()" [label]="t('reports.balanceOverTime')" />
        <p class="note">
          {{ t('reports.netWorthNote') }}
          @if (againstPrices()) {
            {{ t('reports.keepingUpNote', { index: r.priceIndex }) }}
          }
        </p>
      }

      @if (yields.value(); as y) {
        @if (y.accounts.length > 0) {
          <h2>{{ t('reports.yieldTitle') }}</h2>
          <p class="note">
            {{ t('reports.yieldNote', { accounts: accountNames() }) }}
            @if (!y.indexAvailable) {
              {{ t('reports.indexUnavailable') }}
            }
          </p>
          <div class="table-scroll">
            <table class="data">
              <thead>
                <tr>
                  <th>{{ t('common.year') }}</th>
                  <th class="end">{{ t('reports.averageInvested') }}</th>
                  <th class="end">{{ t('reports.earned') }}</th>
                  <th class="end">{{ t('reports.yieldRate') }}</th>
                  @if (y.index; as index) {
                    <th class="end">{{ t('reports.referenceRate', { index }) }}</th>
                    <th class="end">{{ t('reports.ofReference', { index }) }}</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (row of y.years; track row.year) {
                  <tr>
                    <td>
                      {{ row.year }}
                      @if (row.months < 12) {
                        <span class="note">{{
                          t('reports.monthsOnly', { count: row.months })
                        }}</span>
                      }
                    </td>
                    <td class="end num">{{ fmt.money(row.averageBalance) }}</td>
                    <td class="end num" [class.critical]="row.yield < 0">
                      {{ fmt.signed(row.yield) }}
                    </td>
                    <td class="end num">{{ fmt.rate(row.rate) }}</td>
                    @if (y.index) {
                      <td class="end num muted">{{ fmt.rate(row.reference) }}</td>
                      <td
                        class="end num delta"
                        [class.better]="(row.percentOfReference ?? 0) >= 1"
                        [class.worse]="
                          row.percentOfReference !== undefined && row.percentOfReference < 0.9
                        "
                      >
                        {{ fmt.percent(row.percentOfReference) }}
                      </td>
                    }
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
  protected readonly accountNames = computed(() =>
    (this.yields.value()?.accounts ?? []).map((account) => account.text).join(', '),
  );

  /** How far the balance ended from what the balance of the first month needed to become. */
  protected readonly againstPrices = computed(() => {
    const last = this.latest();
    return last?.keepingUp ? { difference: last.balance - last.keepingUp } : null;
  });

  /**
   * The balance is the line. The columns under it are what came in and what went out each
   * month, which is why the line moved; the dashed line is what the balance of the first month
   * had to become to keep buying the same. All of it is money, so it shares one axis.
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
    if (months.length > 1 && months.every((month) => month.keepingUp)) {
      lines.push({
        name: this.translator.text('reports.keepingUp'),
        values: months.map((month) => month.keepingUp!),
        color: 0,
        reference: true,
      });
    }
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
