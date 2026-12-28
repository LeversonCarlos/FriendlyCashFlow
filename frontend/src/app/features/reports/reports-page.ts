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
import { DateRange, RangePreset, presetRange } from '../../core/format/ranges';
import { RangePicker } from '../../shared/range-picker';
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

/** Reports read month by month and reports read year by year keep a period each. */
type Scale = 'months' | 'years';

const PRESETS: Record<Scale, RangePreset[]> = {
  months: ['last6', 'last12', 'last24', 'thisYear', 'lastYear'],
  years: ['last5Years', 'last10Years', 'everything'],
};

/**
 * One question per tab. The period sits on the bar, where the month sits on the other screens,
 * and each report keeps to itself: its own request, its own chart, its own table.
 */
@Component({
  selector: 'fcf-reports-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    TranslocoDirective,
    RangePicker,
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
          @if (scale(); as scale) {
            @if (scale === 'months') {
              <fcf-range-picker [(range)]="months" [presets]="presets.months" />
            } @else {
              <fcf-range-picker [(range)]="years" [presets]="presets.years" />
            }
          }
        </div>
      </header>

      <nav class="screen-strip tab-line" role="tablist">
        @for (option of reports; track option) {
          <button
            type="button"
            role="tab"
            [attr.aria-selected]="report() === option"
            (click)="report.set(option)"
          >
            {{ t('reports.tabs.' + option) }}
          </button>
        }
      </nav>

      <div class="screen-body padded">
        <p class="question">{{ t('reports.questions.' + report()) }}</p>
        @switch (report()) {
          @case ('cashflow') {
            <fcf-cashflow-report [range]="months()" />
          }
          @case ('years') {
            <fcf-years-report [range]="years()" />
          }
          @case ('categories') {
            <fcf-categories-report
              [range]="categoriesView() === 'years' ? years() : months()"
              [(view)]="categoriesView"
            />
          }
          @case ('compare') {
            <fcf-compare-report [range]="months()" />
          }
          @case ('seasonality') {
            <fcf-seasonality-report [range]="years()" />
          }
          @case ('recurring') {
            <fcf-recurring-report />
          }
          @case ('budget') {
            <fcf-budget-report [range]="months()" />
          }
          @case ('netWorth') {
            <fcf-net-worth-report [range]="months()" />
          }
          @case ('commitments') {
            <fcf-commitments-report />
          }
        }
      </div>
    </div>
  `,
  styles: `
    .question {
      margin: 0 0 16px;
      color: var(--fcf-ink-soft);
    }
  `,
})
export class ReportsPage {
  private readonly router = inject(Router);
  private readonly opened = inject(ActivatedRoute).snapshot.queryParamMap.get('report');

  protected readonly reports = REPORTS;
  protected readonly presets = PRESETS;
  protected readonly report = signal<Report>(
    REPORTS.find((report) => report === this.opened) ?? 'cashflow',
  );
  protected readonly months = signal<DateRange>(presetRange('last12'));
  protected readonly years = signal<DateRange>(presetRange('last10Years'));
  protected readonly categoriesView = signal<'period' | 'years'>('period');

  /** Which period the report on screen reads, or none when it has a horizon of its own. */
  protected readonly scale = computed<Scale | null>(() => {
    switch (this.report()) {
      case 'years':
      case 'seasonality':
        return 'years';
      case 'categories':
        return this.categoriesView() === 'years' ? 'years' : 'months';
      case 'recurring':
      case 'commitments':
        return null;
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
