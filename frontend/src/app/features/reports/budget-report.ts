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
import { Params, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { BudgetReportLine, BudgetReport as Report } from '../../core/api/models';
import { YearMonth, firstDay, lastDay } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Viewport } from '../../core/viewport';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { SEARCH_PATH, searchParams } from '../entries/search-link';
import { ReportFigures } from './report-figures';

/** The bars are drawn up to this many times the ceiling; the line of the ceiling sits at 1. */
const SCALE = 1.5;
/** Within this distance of the ceiling a month counts as on it. */
const ON_CEILING = 0.04;
/** How far from the ceiling the colour of a month stops getting stronger. */
const FAR = 0.4;
/** The largest expenses without a ceiling get a line each; the rest are added up. */
const UNPLANNED_SHOWN = 8;

interface Row {
  line: BudgetReportLine;
  /** Average of the period over the ceiling: 1.13 is 13% past it. */
  use: number;
  /** Widths of the two parts of the bar, in % of the track: up to the ceiling and past it. */
  within: number;
  beyond: number;
}

interface Unplanned {
  /** Null for what has no category; left out for the line that adds up the smaller ones. */
  categoryId?: number | null;
  text: string;
  average: number;
  /** Width of the bar against the largest of these, in %. */
  width: number;
}

/**
 * The ceilings against what was really spent. Every category is measured against its own
 * ceiling, so one line serves them all: first the period as a whole, then month by month.
 * Ceilings keep no history, so every month is measured against the ceilings of today.
 */
@Component({
  selector: 'fcf-budget-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    Icon,
    LoadState,
    ReportFigures,
  ],
  styles: `
    td.name.inner {
      padding-left: 20px;
      color: var(--fcf-ink-soft);
    }

    // The bar of each category in a cell of its own: the ceiling is at the same place in all
    // of them, so the dashed line runs down the column as one.
    .scale {
      position: relative;
      width: 42%;
      min-width: 150px;
    }
    .scale::after {
      content: '';
      position: absolute;
      inset-block: 0;
      left: var(--ceiling);
      border-left: 1.5px dashed var(--fcf-ink-soft);
    }
    th.scale span {
      position: absolute;
      bottom: 8px;
      left: calc(var(--ceiling) + 6px);
      color: var(--fcf-ink-soft);
      font-weight: 400;
    }
    .bar {
      position: absolute;
      top: 50%;
      left: 0;
      height: 12px;
      margin-top: -6px;
      background: var(--fcf-flow-out);
    }
    .bar.over {
      left: var(--ceiling);
      background: var(--fcf-critical);
    }
    .unplanned .scale::after {
      content: none;
    }
    // The rule of the heading is right above the first one.
    .unplanned tr:first-child td {
      border-top: 0;
    }

    // One square per month, per category: ink below the ceiling, red past it, stronger the
    // further it is, and the colour of a line when the month ended on the ceiling.
    .by-month {
      th,
      td {
        padding: 2px 1px;
        border-top: 0;
      }
      th.month {
        min-width: 22px;
        color: var(--fcf-ink-soft);
        font-size: 0.78rem;
        font-weight: 400;
        text-align: center;
      }
      td.name {
        padding-right: 12px;
        white-space: nowrap;
      }
      tr.total td {
        padding-bottom: 8px;
        font-weight: 600;
      }
      td.count {
        padding-left: 12px;
        white-space: nowrap;
      }
    }
    .month-cell {
      display: block;
      height: 24px;
      border-radius: 2px;
      background: var(--fcf-line);
    }
    .month-cell.under {
      background: color-mix(in srgb, var(--fcf-ink) calc(var(--tone) * 0.45), transparent);
    }
    .month-cell.over {
      background: color-mix(in srgb, var(--fcf-critical) var(--tone), transparent);
    }
    a.month-cell:hover,
    a.month-cell:focus-visible {
      outline: 2px solid var(--fcf-ink);
      outline-offset: 1px;
    }

    .legend {
      display: flex;
      flex-wrap: wrap;
      gap: 6px 16px;
      color: var(--fcf-ink-soft);
      font-size: 0.86rem;
    }
    .legend span {
      display: inline-flex;
      align-items: center;
      gap: 6px;
    }
    .legend .month-cell {
      width: 14px;
      height: 14px;
      --tone: 65%;
    }

    @media (max-width: 719px) {
      .wide {
        display: none;
      }
      // On a phone the bar, the average and the share have to fit in the width of the screen.
      .scale {
        min-width: 64px;
        width: 30%;
      }
      table.against {
        th:not(:first-child, :last-child),
        td:not(:first-child, :last-child) {
          padding-inline: 5px;
        }
      }
      .by-month {
        th.month {
          min-width: 18px;
          font-size: 0.72rem;
        }
        td.name {
          padding-right: 6px;
          line-height: 1.2;
        }
      }
      // A year fits across the screen: the months share what the names leave. A longer period
      // keeps the width of its months and slides.
      .by-month.year {
        table-layout: fixed;

        th:first-child {
          width: 112px;
        }
        th.month {
          min-width: 0;
          padding-inline: 0;
        }
        td.name {
          white-space: normal;
        }
      }
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        @if (r.lines.length === 0) {
          <section class="empty">
            <fcf-icon name="budget" [size]="30" />
            <h3>{{ t('budget.emptyTitle') }}</h3>
            <p>{{ t('reports.budget.empty') }}</p>
            <div class="actions">
              <a matButton="filled" routerLink="/budget">{{ t('reports.budget.setCeilings') }}</a>
            </div>
          </section>
        } @else {
          <ng-template fcfReportFigures>
            <section class="screen-strip figures">
              <div class="figure">
                <span class="label">{{ t('reports.budget.ceiling') }}</span>
                <span class="value">{{ fmt.tight(r.budget) }}</span>
              </div>
              <div class="figure">
                <span class="label">{{ t('reports.budget.average') }}</span>
                <span class="value" [class.critical]="r.average > r.budget">{{
                  fmt.tight(r.average)
                }}</span>
                <span class="note keep">{{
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
                <span class="label">{{ t('reports.budget.unplanned') }}</span>
                <span class="value">{{ fmt.tight(unplannedAverage()) }}</span>
              </div>
            </section>
          </ng-template>

          <h2 class="section-head">{{ t('reports.budget.againstTitle') }}</h2>
          <div class="table-scroll">
            <table class="data against" [style.--ceiling]="ceilingAt">
              <thead>
                <tr>
                  <th>{{ t('entries.category') }}</th>
                  <th class="scale">
                    <span>{{ t('reports.budget.ceilingLine') }}</span>
                  </th>
                  <th class="end">{{ t('reports.monthlyAverage') }}</th>
                  <th class="end wide">{{ t('budget.ceiling') }}</th>
                  <th class="end">{{ t('reports.budget.use') }}</th>
                </tr>
              </thead>
              <tbody>
                @for (row of rows(); track row.line.categoryId) {
                  <tr>
                    <td class="name" [class.inner]="!row.line.counted">
                      <a
                        class="drill"
                        [routerLink]="search"
                        [queryParams]="entries(row.line.categoryId)"
                        >{{ row.line.categoryText }}</a
                      >
                    </td>
                    <td class="scale">
                      <span class="bar" [style.width.%]="row.within"></span>
                      @if (row.beyond) {
                        <span class="bar over" [style.width.%]="row.beyond"></span>
                      }
                    </td>
                    <td class="end num" [class.critical]="row.use > 1">
                      {{ fmt.tight(row.line.average) }}
                    </td>
                    <td class="end num wide">{{ fmt.tight(row.line.budget) }}</td>
                    <td class="end num" [class.critical]="row.use > 1">
                      {{ fmt.percent(row.use) }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          @if (unplanned().length > 0) {
            <h2 class="section-head">{{ t('reports.budget.unplannedTitle') }}</h2>
            <div class="table-scroll">
              <table class="data unplanned">
                <tbody>
                  @for (item of unplanned(); track item.text) {
                    <tr>
                      <td class="name">
                        @if (item.categoryId !== undefined) {
                          <a
                            class="drill"
                            [routerLink]="search"
                            [queryParams]="entries(item.categoryId)"
                            >{{ item.text }}</a
                          >
                        } @else {
                          {{ item.text }}
                        }
                      </td>
                      <td class="scale">
                        <span class="bar" [style.width.%]="item.width"></span>
                      </td>
                      <td class="end num">{{ fmt.tight(item.average) }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }

          <h2 class="section-head">{{ t('reports.budget.monthByMonth') }}</h2>
          <div class="table-scroll">
            <table class="data by-month" [class.year]="r.months.length <= 12">
              <thead>
                <tr>
                  <th>{{ t('entries.category') }}</th>
                  @for (month of r.months; track $index) {
                    <th class="month" [attr.aria-label]="fmt.month(month)">
                      {{ monthLabel(month, $index, r.months.length) }}
                    </th>
                  }
                  <th class="end wide">{{ t('reports.budget.monthsOver') }}</th>
                </tr>
              </thead>
              <tbody>
                <tr class="total">
                  <td class="name">{{ t('reports.budget.allCeilings') }}</td>
                  @for (spent of r.monthly; track $index) {
                    <td>
                      <span
                        [class]="tone(spent, r.budget)"
                        [style.--tone]="strength(spent, r.budget)"
                        [matTooltip]="cell(r.months[$index], spent, r.budget)"
                      ></span>
                    </td>
                  }
                  <td class="end num count wide">
                    {{ t('reports.budget.outOf', { count: r.monthsOver, total: r.months.length }) }}
                  </td>
                </tr>
                @for (row of rows(); track row.line.categoryId) {
                  <tr>
                    <td class="name" [class.inner]="!row.line.counted">
                      {{ row.line.categoryText }}
                    </td>
                    @for (spent of row.line.monthly; track $index) {
                      <td>
                        <a
                          [routerLink]="search"
                          [queryParams]="entries(row.line.categoryId, r.months[$index])"
                          [class]="tone(spent, row.line.budget)"
                          [style.--tone]="strength(spent, row.line.budget)"
                          [matTooltip]="cell(r.months[$index], spent, row.line.budget)"
                          [attr.aria-label]="cell(r.months[$index], spent, row.line.budget)"
                        ></a>
                      </td>
                    }
                    <td class="end num count wide">
                      {{
                        t('reports.budget.outOf', {
                          count: row.line.monthsOver,
                          total: r.months.length,
                        })
                      }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <div class="legend">
            <span><i class="month-cell under"></i>{{ t('reports.budget.under') }}</span>
            <span><i class="month-cell"></i>{{ t('reports.budget.onCeiling') }}</span>
            <span><i class="month-cell over"></i>{{ t('reports.budget.over') }}</span>
          </div>
        }
      }
    </div>
  `,
})
export class BudgetReport {
  private readonly api = inject(InsightsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly viewport = inject(Viewport);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Report>();
  protected readonly ceilingAt = `${100 / SCALE}%`;

  protected readonly share = computed(() => {
    const report = this.data.value();
    return report?.budget ? report.average / report.budget : null;
  });

  /**
   * The ceilings that went furthest past, in money, come first; a ceiling inside another one
   * stays under it, since it is a detail of it.
   */
  protected readonly rows = computed<Row[]>(() => {
    const lines = this.data.value()?.lines ?? [];
    const row = (line: BudgetReportLine): Row => {
      const use = line.budget ? line.average / line.budget : 0;
      return {
        line,
        use,
        within: (Math.min(use, 1) / SCALE) * 100,
        beyond: use > 1 ? ((Math.min(use, SCALE) - 1) / SCALE) * 100 : 0,
      };
    };
    const past = (line: BudgetReportLine) => line.average - line.budget;
    const details = lines.filter((line) => !line.counted);
    return lines
      .filter((line) => line.counted)
      .sort((a, b) => past(b) - past(a))
      .flatMap((line) => [
        row(line),
        ...details
          .filter((detail) => detail.categoryText.startsWith(line.categoryText + ' / '))
          .map(row),
      ]);
  });

  /** What no ceiling covers, as an average per month so that it reads like the ceilings do. */
  protected readonly unplanned = computed<Unplanned[]>(() => {
    const report = this.data.value();
    const months = Math.max(1, report?.months.length ?? 1);
    const items = report?.unplanned ?? [];
    const shown: Omit<Unplanned, 'width'>[] = items.slice(0, UNPLANNED_SHOWN).map((item) => ({
      categoryId: item.categoryId ?? null,
      text: item.categoryText,
      average: item.total / months,
    }));
    const rest = items.slice(UNPLANNED_SHOWN);
    if (rest.length > 0) {
      shown.push({
        text: this.translator.text('reports.budget.others', { count: rest.length }),
        average: rest.reduce((sum, item) => sum + item.total, 0) / months,
      });
    }
    const largest = Math.max(0.01, ...shown.map((item) => item.average));
    return shown.map((item) => ({ ...item, width: (item.average / largest) * 100 }));
  });

  protected readonly unplannedAverage = computed(() =>
    this.unplanned().reduce((sum, item) => sum + item.average, 0),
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
    void this.data.load(() => this.api.budget(from, to));
  }

  /** The entries behind a bar or a square: of the whole period, or of one month of it. */
  protected readonly search = SEARCH_PATH;

  /** The expenses of a category, or of none, in the period of the report or in one month of it. */
  protected entries(categoryId: number | null, month?: YearMonth): Params {
    const { from, to } = month ? { from: firstDay(month), to: lastDay(month) } : this.range();
    return searchParams({ type: 'expense', categoryId, from, to });
  }

  /**
   * January carries the year when the period crosses one. Across a phone a month of a year has
   * the width of a letter: its initial, as on a calendar.
   */
  protected monthLabel(month: YearMonth, index: number, months: number): string {
    if (this.viewport.phone() && months <= 12) {
      return this.fmt.monthShort(month).charAt(0).toUpperCase();
    }
    return this.fmt.monthShort(month, index > 0 && month.month === 1);
  }

  protected tone(spent: number, ceiling: number): string {
    const distance = ceiling ? spent / ceiling - 1 : 0;
    if (Math.abs(distance) <= ON_CEILING) return 'month-cell';
    return distance > 0 ? 'month-cell over' : 'month-cell under';
  }

  protected strength(spent: number, ceiling: number): string {
    const distance = Math.abs(ceiling ? spent / ceiling - 1 : 0);
    return `${Math.round(18 + Math.min(distance / FAR, 1) * 62)}%`;
  }

  protected cell(month: YearMonth, spent: number, ceiling: number): string {
    const share = this.fmt.percent(ceiling ? spent / ceiling : null);
    return `${this.fmt.month(month)}: ${this.fmt.money(spent)} / ${this.fmt.money(ceiling)} (${share})`;
  }
}
