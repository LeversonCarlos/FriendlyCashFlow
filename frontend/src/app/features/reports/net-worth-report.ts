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
import { NetWorthReport as NetWorth, YieldReport } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../../shared/account-types';
import { Chart } from '../../shared/charts/chart';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';
import { ReportFigures } from './report-figures';

/** What there is: the balance over time, in which accounts it is, and what the invested part paid. */
@Component({
  selector: 'fcf-net-worth-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Chart, Icon, LoadState, ReportFigures],
  styles: `
    .group td {
      font-weight: 600;

      fcf-icon {
        margin-right: 6px;
        vertical-align: -3px;
        color: var(--fcf-ink-soft);
      }
    }
    td.inside:first-child {
      padding-left: 30px;
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <ng-template fcfReportFigures>
          <section class="screen-strip figures one-line">
            <div class="figure half">
              <span class="label">{{ t('reports.balanceNow') }}</span>
              <span class="value" [class.critical]="(latest()?.balance ?? 0) < 0">
                {{ fmt.tight(latest()?.balance) }}
              </span>
            </div>
            <div class="figure half">
              <span class="label">{{ t('reports.changeInPeriod') }}</span>
              <span class="value num" [class.critical]="r.change < 0">
                {{ fmt.tightSigned(r.change) }}
              </span>
            </div>
          </section>
        </ng-template>

        <fcf-chart [options]="chart()" [label]="t('reports.balanceOverTime')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('entries.account') }}</th>
                <th class="end">{{ t('reports.openingBalance') }}</th>
                <th class="end">{{ t('reports.balanceNow') }}</th>
                <th class="end beyond-phone">{{ t('reports.changeInPeriod') }}</th>
              </tr>
            </thead>
            <tbody>
              @for (group of groups(); track group.type) {
                <tr class="group">
                  <td>
                    <fcf-icon [name]="icons[group.type]" [size]="16" />
                    {{ t('accountTypes.' + group.type) }}
                  </td>
                  <td class="end num">{{ fmt.tight(group.opening) }}</td>
                  <td class="end num" [class.critical]="group.balance < 0">
                    {{ fmt.tight(group.balance) }}
                  </td>
                  <td class="end num beyond-phone">
                    {{ fmt.tightSigned(group.balance - group.opening) }}
                  </td>
                </tr>
                @for (account of group.accounts; track account.accountId) {
                  <tr>
                    <td class="inside">{{ account.text }}</td>
                    <td class="end num muted">{{ fmt.tight(account.opening) }}</td>
                    <td class="end num" [class.critical]="account.balance < 0">
                      {{ fmt.tight(account.balance) }}
                    </td>
                    <td class="end num muted beyond-phone">
                      {{ fmt.tightSigned(account.balance - account.opening) }}
                    </td>
                  </tr>
                }
              }
            </tbody>
          </table>
        </div>
      }

      @if (yields.value(); as y) {
        @if (y.accounts.length > 0) {
          <h2 class="section-head">{{ t('reports.yieldTitle') }}</h2>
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
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);
  protected readonly icons = ACCOUNT_ICON;

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<NetWorth>();
  protected readonly yields = new Loadable<YieldReport>();

  protected readonly latest = computed(() => this.data.value()?.months.at(-1) ?? null);

  /** The accounts under their type, as on the home screen, each type with its total. */
  protected readonly groups = computed(() => {
    const accounts = this.data.value()?.accounts ?? [];
    const sum = (list: typeof accounts, of: 'opening' | 'balance') =>
      list.reduce((total, account) => total + account[of], 0);
    return ACCOUNT_TYPES.map((type) => {
      const inside = accounts.filter((account) => account.type === type);
      return {
        type,
        opening: sum(inside, 'opening'),
        balance: sum(inside, 'balance'),
        accounts: inside,
      };
    }).filter((group) => group.accounts.length > 0);
  });

  protected readonly chart = computed(() => {
    const months = this.data.value()?.months ?? [];
    if (months.length === 0) return this.charts.over([], []);
    return this.charts.overMonths(
      months,
      [],
      [
        {
          name: this.translator.text('reports.balance'),
          values: months.map((month) => month.balance),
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
    void this.data.load(() => this.insights.netWorth(from, to));
    void this.yields.load(() => this.insights.yield(from, to));
  }
}
