import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { BudgetReport as Report } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

/**
 * The ceilings against what was really spent, month by month: whether the plan holds, which
 * categories break it and how often. Ceilings keep no history, so every month is measured
 * against the ceilings of today.
 */
@Component({
  selector: 'fcf-budget-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    Chart,
    Icon,
    LoadState,
  ],
  styles: `
    // One mark per month of the period, in order: filled where the category went past its ceiling.
    .marks {
      display: inline-flex;
      gap: 3px;
      vertical-align: middle;
    }
    .marks span {
      width: 8px;
      height: 14px;
      border-radius: 2px;
      background: var(--fcf-line);
    }
    .marks span.over {
      background: var(--fcf-critical);
    }
    td.name.inner {
      padding-left: 20px;
      color: var(--fcf-ink-soft);
    }
    @media (max-width: 719px) {
      .months-col {
        display: none;
      }
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        @if (r.lines.length === 0) {
          <section class="panel empty">
            <fcf-icon name="budget" [size]="30" />
            <h3>{{ t('budget.emptyTitle') }}</h3>
            <p>{{ t('reports.budget.empty') }}</p>
            <div class="actions">
              <a matButton="filled" routerLink="/budget">{{ t('reports.budget.setCeilings') }}</a>
            </div>
          </section>
        } @else {
          <section class="figures">
            <div class="figure">
              <span class="label">{{ t('reports.budget.ceiling') }}</span>
              <span class="value">{{ fmt.money(r.budget) }}</span>
              <span class="note">{{ t('reports.budget.ceilingNote') }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('reports.budget.average') }}</span>
              <span class="value" [class.critical]="r.average > r.budget">{{
                fmt.money(r.average)
              }}</span>
              <span class="note">{{
                t('reports.budget.ofCeiling', { share: fmt.percent(share()) })
              }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('reports.budget.monthsOver') }}</span>
              <span class="value" [class.critical]="r.monthsOver > 0">{{
                t('reports.budget.outOf', { count: r.monthsOver, total: r.months.length })
              }}</span>
            </div>
            <div class="figure">
              <span class="label">{{ t('reports.budget.excess') }}</span>
              <span class="value" [class.critical]="r.excess > 0">{{ fmt.money(r.excess) }}</span>
              <span class="note">{{ t('reports.budget.excessNote') }}</span>
            </div>
          </section>

          <fcf-chart [options]="chart()" [label]="t('reports.tabs.budget')" />

          <div class="table-scroll">
            <table class="data">
              <thead>
                <tr>
                  <th>{{ t('entries.category') }}</th>
                  <th class="end">{{ t('budget.ceiling') }}</th>
                  <th class="end">{{ t('reports.monthlyAverage') }}</th>
                  <th class="end">{{ t('reports.budget.use') }}</th>
                  <th class="months-col">{{ t('reports.budget.monthByMonth') }}</th>
                  <th class="end">{{ t('reports.budget.monthsOver') }}</th>
                  <th class="end">{{ t('reports.budget.excess') }}</th>
                </tr>
              </thead>
              <tbody>
                @for (line of r.lines; track line.categoryId) {
                  <tr>
                    <td class="name" [class.inner]="!line.counted">
                      <a
                        class="drill"
                        routerLink="/entries"
                        [queryParams]="{
                          view: 'search',
                          category: line.categoryId,
                          from: range().from,
                          to: range().to,
                        }"
                        >{{ line.categoryText }}</a
                      >
                    </td>
                    <td class="end num">{{ fmt.money(line.budget) }}</td>
                    <td class="end num" [class.critical]="line.average > line.budget">
                      {{ fmt.money(line.average) }}
                    </td>
                    <td class="end num">
                      {{ fmt.percent(line.budget ? line.average / line.budget : null) }}
                    </td>
                    <td class="months-col">
                      <span class="marks">
                        @for (spent of line.monthly; track $index) {
                          <span
                            [class.over]="spent > line.budget"
                            [matTooltip]="fmt.month(r.months[$index]) + ': ' + fmt.money(spent)"
                          ></span>
                        }
                      </span>
                    </td>
                    <td class="end num">{{ line.monthsOver || '' }}</td>
                    <td class="end num" [class.critical]="line.excess > 0">
                      {{ line.excess ? fmt.money(line.excess) : '' }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          <p class="note">{{ t('reports.budget.todayCeilings') }}</p>
        }
      }
    </div>
  `,
})
export class BudgetReport {
  private readonly api = inject(InsightsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Report>();

  protected readonly share = computed(() => {
    const report = this.data.value();
    return report?.budget ? report.average / report.budget : null;
  });

  protected readonly chart = computed(() => {
    const report = this.data.value();
    const months = report?.months ?? [];
    return this.charts.overMonths(
      months,
      [
        {
          name: this.translator.text('reports.budget.spent'),
          values: report?.monthly ?? [],
          color: 1,
        },
      ],
      [
        {
          name: this.translator.text('budget.ceiling'),
          values: months.map(() => report?.budget ?? 0),
          color: 0,
          reference: true,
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
    void this.data.load(() => this.api.budget(from, to));
  }
}
