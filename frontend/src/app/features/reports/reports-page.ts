import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { DateRange, presetRange } from '../../core/format/ranges';
import { PeriodPicker } from '../../shared/period-picker';
import { TabLine } from '../../shared/tab-line';
import { BudgetReport } from './budget-report';
import { CashflowReport } from './cashflow-report';
import { CategoriesReport } from './categories-report';
import { CommitmentsReport } from './commitments-report';
import { Grouping } from './grouping';
import { NetWorthReport } from './net-worth-report';
import { ReportField } from './report-figures';

const REPORTS = ['cashflow', 'categories', 'budget', 'netWorth', 'commitments'] as const;
type Report = (typeof REPORTS)[number];

/**
 * One question per tab. The period sits on the bar, where the month sits on the other screens,
 * and each report keeps to itself: its own request, its own chart, its own table.
 */
@Component({
  selector: 'fcf-reports-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [ReportField],
  imports: [
    NgTemplateOutlet,
    TranslocoDirective,
    PeriodPicker,
    TabLine,
    BudgetReport,
    CashflowReport,
    CategoriesReport,
    CommitmentsReport,
    NetWorthReport,
  ],
  template: `
    <div class="screen" *transloco="let t">
      <header class="screen-head">
        <h1>{{ t('reports.title') }}</h1>
        <div class="tools">
          @if (report() === 'commitments') {
            <fcf-period-picker ahead [(range)]="ahead" />
          } @else {
            <fcf-period-picker [(range)]="past" />
          }
        </div>
      </header>

      <fcf-tab-line [options]="reports" [(selected)]="report" [label]="t('reports.title')">
        <ng-template let-option>{{ t('reports.tabs.' + option) }}</ng-template>
      </fcf-tab-line>

      <ng-container [ngTemplateOutlet]="field.figures()" />

      <div class="screen-body padded">
        @switch (report()) {
          @case ('cashflow') {
            <fcf-cashflow-report [range]="past()" [(chosen)]="grouping" />
          }
          @case ('categories') {
            <fcf-categories-report [range]="past()" [(chosen)]="grouping" />
          }
          @case ('budget') {
            <fcf-budget-report [range]="past()" />
          }
          @case ('netWorth') {
            <fcf-net-worth-report [range]="past()" />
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

  protected readonly field = inject(ReportField);
  protected readonly reports = REPORTS;
  protected readonly report = signal<Report>(
    REPORTS.find((report) => report === this.opened) ?? 'cashflow',
  );
  /** What was and what is still to come keep a period each: going between them undoes neither. */
  protected readonly past = signal<DateRange>(presetRange('last12'));
  protected readonly ahead = signal<DateRange>(presetRange('next12'));
  protected readonly grouping = signal<Grouping | null>(null);

  constructor() {
    // The tab stays in the address so a reload comes back to the same report.
    effect(() => {
      void this.router.navigate([], { replaceUrl: true, queryParams: { report: this.report() } });
    });
  }
}
