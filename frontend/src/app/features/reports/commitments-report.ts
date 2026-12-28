import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { RecurrencesApi } from '../../core/api/ledger.api';
import { Commitments, Recurrence } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { SeriesDialog } from '../recurrences/series-dialog';
import { ReportCharts } from './report-charts';

const HORIZONS = [6, 12, 24];

/**
 * What is already promised for the months ahead: installments, fixed bills and one-off entries.
 * Under the numbers, the series they come from, each one open to review.
 */
@Component({
  selector: 'fcf-commitments-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatTooltipModule, TranslocoDirective, Chart, Icon, LoadState],
  styles: `
    h3 {
      margin: 6px 0 -6px;
    }
    td.act {
      width: 40px;
      padding-block: 0;
    }
    td.where {
      white-space: nowrap;
    }
  `,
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

        @for (group of groups(); track group.title) {
          @if (group.items.length > 0) {
            <h3>{{ t(group.title) }}</h3>
            <div class="table-scroll">
              <table class="data">
                <thead>
                  <tr>
                    <th>{{ t('entries.description') }}</th>
                    <th>{{ t('entries.account') }}</th>
                    <th>{{ t('reports.series.next') }}</th>
                    <th class="end">{{ t('reports.series.left') }}</th>
                    <th class="end">{{ t('entries.value') }}</th>
                    @if (session.canEdit()) {
                      <th></th>
                    }
                  </tr>
                </thead>
                <tbody>
                  @for (item of group.items; track item.id) {
                    <tr>
                      <td>
                        {{ item.text }}
                        @if (item.categoryText) {
                          <span class="note"> {{ item.categoryText }}</span>
                        }
                      </td>
                      <td class="where">{{ item.accountText }}</td>
                      <td class="num">{{ fmt.date(item.nextDueDate) }}</td>
                      <td class="end num">
                        {{
                          item.openEnded
                            ? t('reports.series.noEnd')
                            : t('reports.series.leftOf', {
                                left: item.remaining,
                                total: item.total,
                              })
                        }}
                      </td>
                      <td class="end num" [class.income]="item.type === 'income'">
                        {{ fmt.money(item.value) }}
                      </td>
                      @if (session.canEdit()) {
                        <td class="act">
                          <button
                            matIconButton
                            type="button"
                            [matTooltip]="t('recurrences.review.action')"
                            [attr.aria-label]="t('common.editNamed', { name: item.text })"
                            (click)="review(item)"
                          >
                            <fcf-icon name="edit" [size]="18" />
                          </button>
                        </td>
                      }
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        }
      }
    </div>
  `,
})
export class CommitmentsReport {
  private readonly api = inject(InsightsApi);
  private readonly recurrences = inject(RecurrencesApi);
  private readonly dialog = inject(MatDialog);
  protected readonly session = inject(Session);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  protected readonly horizons = HORIZONS;
  protected readonly horizon = signal(12);
  protected readonly data = new Loadable<Commitments>();
  /** The series still running. They fail quietly: the report stands without their list. */
  private readonly series = signal<Recurrence[]>([]);
  protected readonly groups = computed(() => {
    const running = this.series().filter((item) => item.remaining > 0);
    return [
      {
        title: 'recurrences.installmentsTitle',
        items: running.filter((item) => !item.openEnded),
      },
      { title: 'recurrences.fixedTitle', items: running.filter((item) => item.openEnded) },
    ];
  });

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
    void this.recurrences
      .list()
      .then((series) => this.series.set(series))
      .catch(() => this.series.set([]));
  }

  protected review(item: Recurrence): void {
    this.dialog
      .open<SeriesDialog, Recurrence, boolean>(SeriesDialog, { data: item, width: '460px' })
      .afterClosed()
      .subscribe((saved) => saved && this.catalog.ledgerChanged());
  }
}
