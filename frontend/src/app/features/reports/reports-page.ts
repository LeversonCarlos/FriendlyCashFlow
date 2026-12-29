import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { DateRange, presetRange } from '../../core/format/ranges';
import { PeriodPicker } from '../../shared/period-picker';
import { TabLine } from '../../shared/tab-line';
import { BudgetReport } from './budget-report';
import { CashflowReport } from './cashflow-report';
import { CategoriesReport } from './categories-report';
import { CommitmentsReport } from './commitments-report';
import { CompareReport } from './compare-report';
import { NetWorthReport } from './net-worth-report';
import { RecurringReport } from './recurring-report';
import { SeasonalityReport } from './seasonality-report';
import { YearsReport } from './years-report';

const REPORTS = [
  'cashflow',
  'years',
  'categories',
  'compare',
  'seasonality',
  'recurring',
  'budget',
  'netWorth',
  'commitments',
] as const;
type Report = (typeof REPORTS)[number];

/**
 * Reports read month by month, reports read year by year and the one about what is still to
 * come keep a period each: going from one report to another does not undo what was chosen.
 */
type Scale = 'months' | 'years' | 'ahead';

/**
 * One question per tab. The period sits on the bar, where the month sits on the other screens,
 * and each report keeps to itself: its own request, its own chart, its own table.
 */
@Component({
  selector: 'fcf-reports-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TranslocoDirective,
    PeriodPicker,
    TabLine,
    BudgetReport,
    CashflowReport,
    CategoriesReport,
    CommitmentsReport,
    CompareReport,
    NetWorthReport,
    RecurringReport,
    SeasonalityReport,
    YearsReport,
  ],
  template: `
    <div class="screen" *transloco="let t">
      <header class="screen-head">
        <h1>{{ t('reports.title') }}</h1>
        <div class="tools">
          @switch (scale()) {
            @case ('months') {
              <fcf-period-picker [(range)]="months" />
            }
            @case ('years') {
              <fcf-period-picker [(range)]="years" />
            }
            @case ('ahead') {
              <fcf-period-picker ahead [(range)]="ahead" />
            }
          }
        </div>
      </header>

      <fcf-tab-line [options]="reports" [(selected)]="report" [label]="t('reports.title')">
        <ng-template let-option>{{ t('reports.tabs.' + option) }}</ng-template>
      </fcf-tab-line>

      <div class="screen-body padded">
        @switch (report()) {
          @case ('cashflow') {
            <fcf-cashflow-report [range]="months()" />
          }
          @case ('years') {
            <fcf-years-report [range]="years()" />
          }
          @case ('categories') {
            <fcf-categories-report [range]="months()" />
          }
          @case ('compare') {
            <fcf-compare-report [range]="months()" />
          }
          @case ('seasonality') {
            <fcf-seasonality-report [range]="years()" />
          }
          @case ('recurring') {
            <fcf-recurring-report [range]="months()" />
          }
          @case ('budget') {
            <fcf-budget-report [range]="months()" />
          }
          @case ('netWorth') {
            <fcf-net-worth-report [range]="months()" />
          }
          @case ('commitments') {
            <fcf-commitments-report [range]="ahead()" />
          }
        }
      </div>
    </div>
  `,
  styles: `
    @use 'styles/viewport';

    // Where the screen scrolls whole, the line of reports stays in sight under the bar.
    @include viewport.flowing {
      fcf-tab-line {
        position: sticky;
        top: var(--fcf-head-height);
        z-index: 3;
      }

      .screen {
        --fcf-sticky-top: calc(var(--fcf-head-height) + 43px);
      }
    }
  `,
})
export class ReportsPage {
  private readonly router = inject(Router);
  private readonly opened = inject(ActivatedRoute).snapshot.queryParamMap.get('report');

  protected readonly reports = REPORTS;
  protected readonly report = signal<Report>(
    REPORTS.find((report) => report === this.opened) ?? 'cashflow',
  );
  protected readonly months = signal<DateRange>(presetRange('last12'));
  protected readonly years = signal<DateRange>(presetRange('last10Years'));
  protected readonly ahead = signal<DateRange>(presetRange('next12'));

  /** Which period the report on screen reads, or none when it always reads the same stretch. */
  protected readonly scale = computed<Scale | null>(() => {
    switch (this.report()) {
      case 'years':
      case 'seasonality':
        return 'years';
      case 'commitments':
        return 'ahead';
      default:
        return 'months';
    }
  });

  constructor() {
    // The tab stays in the address so a reload comes back to the same report.
    effect(() => {
      void this.router.navigate([], { replaceUrl: true, queryParams: { report: this.report() } });
    });
  }
}
