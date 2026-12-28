import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { CategoryReport, EntryType } from '../../core/api/models';
import { CategoryShareReport, CategoryYear, ReportsApi } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { Series } from '../../shared/charts/options';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { ChoiceFilter, injectChoices } from '../../shared/pickers/choice';
import { ReportCharts } from './report-charts';

type View = 'period' | 'years';
type Measure = 'shareOfIncome' | 'shareOfExpense' | 'amount' | 'real';

/** Categories drawn on their own in the monthly chart; the rest are summed as "Other". */
const CHARTED = 5;

interface Crumb {
  id: number;
  text: string;
}

/**
 * Where the money went and where it came from. "In the period" ranks the categories and shows
 * them month by month; "Year by year" puts each category beside what was earned that year, which
 * is how to tell that housing took 18% of the income then and takes 20% now.
 */
@Component({
  selector: 'fcf-categories-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    Chart,
    ChoiceFilter,
    Icon,
    LoadState,
  ],
  styles: `
    .matrix {
      th,
      td {
        white-space: nowrap;
      }

      // The darker the cell, the larger the figure: the trend of a line is seen before it is read.
      td.cell {
        background: color-mix(in srgb, var(--fcf-series-1) calc(var(--weight) * 42%), transparent);
      }
    }
    .meter {
      width: 160px;
      height: 6px;
      margin-top: 6px;
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <div class="controls">
        <div class="segmented" role="group">
          <button
            type="button"
            [attr.aria-pressed]="type() === 'expense'"
            (click)="choose('expense')"
          >
            {{ t('categories.expenses') }}
          </button>
          <button
            type="button"
            [attr.aria-pressed]="type() === 'income'"
            (click)="choose('income')"
          >
            {{ t('categories.income') }}
          </button>
        </div>
        <div class="segmented" role="group">
          <button
            type="button"
            [attr.aria-pressed]="view() === 'period'"
            (click)="view.set('period')"
          >
            {{ t('reports.inPeriod') }}
          </button>
          <button
            type="button"
            [attr.aria-pressed]="view() === 'years'"
            (click)="view.set('years')"
          >
            {{ t('reports.yearByYear') }}
          </button>
        </div>
        @if (view() === 'years') {
          <fcf-choice
            [label]="t('reports.measure')"
            [filters]="false"
            [options]="measureChoices()"
            [(value)]="measure"
          />
        }
        @if (trail().length > 0) {
          <nav class="trail" [attr.aria-label]="t('reports.trail')">
            <button type="button" (click)="climb(0)">{{ t('reports.allCategories') }}</button>
            @for (crumb of trail(); track crumb.id; let depth = $index) {
              <fcf-icon name="chevron-right" [size]="14" />
              <button type="button" [disabled]="$last" (click)="climb(depth + 1)">
                {{ crumb.text }}
              </button>
            }
          </nav>
        }
      </div>

      @if (view() === 'period') {
        <fcf-load-state [of]="period" (retry)="load()" />
        @if (period.value(); as r) {
          @if (r.items.length > 0) {
            <fcf-chart [options]="chart()" [label]="t('reports.monthByMonth')" />
            <div class="table-scroll">
              <table class="data">
                <thead>
                  <tr>
                    <th>{{ t('entries.category') }}</th>
                    <th class="end">{{ t('common.total') }}</th>
                    <th class="end">{{ t('reports.share') }}</th>
                    <th class="end">{{ t('reports.cumulative') }}</th>
                    <th class="end">{{ t('reports.monthlyAverage') }}</th>
                    <th></th>
                  </tr>
                </thead>
                <tbody>
                  @for (item of r.items; track item.text) {
                    <tr>
                      <td>
                        @if (item.hasChildren && item.categoryId) {
                          <button
                            type="button"
                            class="drill"
                            (click)="drill({ id: item.categoryId, text: item.text })"
                          >
                            {{ item.text }} <fcf-icon name="chevron-right" [size]="14" />
                          </button>
                        } @else {
                          {{ item.text }}
                        }
                        <div class="meter" [class.expense]="type() === 'expense'">
                          <span [style.width.%]="(item.share / largestShare()) * 100"></span>
                        </div>
                      </td>
                      <td class="end num">{{ fmt.money(item.total) }}</td>
                      <td class="end num">{{ fmt.rate(item.share) }}</td>
                      <td class="end num muted">{{ fmt.rate(item.cumulativeShare) }}</td>
                      <td class="end num">{{ fmt.money(item.monthlyAverage) }}</td>
                      <td class="end">
                        <button
                          matIconButton
                          type="button"
                          [matTooltip]="t('reports.seeEntries')"
                          [attr.aria-label]="t('reports.seeEntries')"
                          (click)="seeEntries(item.categoryId)"
                        >
                          <fcf-icon name="search" />
                        </button>
                      </td>
                    </tr>
                  }
                </tbody>
                <tfoot>
                  <tr>
                    <td>{{ t('common.total') }}</td>
                    <td class="end num">{{ fmt.money(r.total) }}</td>
                    <td colspan="4"></td>
                  </tr>
                </tfoot>
              </table>
            </div>
          } @else {
            <div class="empty">
              <fcf-icon name="chart" [size]="30" />
              <h3>{{ t('reports.emptyTitle') }}</h3>
              <p>{{ t('reports.empty') }}</p>
            </div>
          }
        }
      } @else {
        <fcf-load-state [of]="years" (retry)="load()" />
        @if (years.value(); as r) {
          <p class="note">
            {{ t('reports.measureNotes.' + measure()) }}
            @if (measure() === 'real' && r.reference) {
              {{
                t('reports.realNote', { index: r.reference.index, month: fmt.month(r.reference) })
              }}
            }
          </p>
          <div class="table-scroll">
            <table class="data matrix">
              <thead>
                <tr>
                  <th>{{ t('entries.category') }}</th>
                  @for (year of r.years; track year.year) {
                    <th class="end">{{ year.year }}</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (category of r.categories; track category.text) {
                  <tr>
                    <td>
                      @if (category.hasChildren && category.categoryId) {
                        <button
                          type="button"
                          class="drill"
                          (click)="drill({ id: category.categoryId, text: category.text })"
                        >
                          {{ category.text }} <fcf-icon name="chevron-right" [size]="14" />
                        </button>
                      } @else {
                        {{ category.text }}
                      }
                    </td>
                    @for (year of category.years; track year.year) {
                      <td class="end num cell" [style.--weight]="weight(year)">
                        {{ show(year) }}
                      </td>
                    }
                  </tr>
                }
              </tbody>
              <tfoot>
                <tr>
                  <td>{{ t('reports.yearIncome') }}</td>
                  @for (year of r.years; track year.year) {
                    <td class="end num">{{ fmt.compact(year.income) }}</td>
                  }
                </tr>
              </tfoot>
            </table>
          </div>
        }
      }
    </div>
  `,
})
export class CategoriesReport {
  private readonly insights = inject(InsightsApi);
  private readonly reports = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  /** The period for the ranking, and the span of years for the year-by-year table. */
  readonly range = input.required<DateRange>();
  readonly view = model<View>('period');

  protected readonly type = signal<EntryType>('expense');
  protected readonly measure = signal<Measure>('shareOfIncome');
  private readonly choices = injectChoices();
  protected readonly measureChoices = computed(() =>
    this.choices(
      this.measures().map((measure) => [measure, 'reports.measures.' + measure] as const),
    ),
  );
  protected readonly trail = signal<Crumb[]>([]);

  protected readonly period = new Loadable<CategoryReport>();
  protected readonly years = new Loadable<CategoryShareReport>();

  protected readonly measures = computed<Measure[]>(() => [
    'shareOfIncome',
    ...(this.type() === 'expense' ? (['shareOfExpense'] as const) : []),
    'amount',
    ...(this.years.value()?.indexAvailable ? (['real'] as const) : []),
  ]);

  protected readonly largestShare = computed(() =>
    Math.max(0.0001, ...(this.period.value()?.items ?? []).map((item) => item.share)),
  );
  /** The largest figure of the table, against which every cell is tinted. */
  private readonly largest = computed(() =>
    Math.max(
      0.0001,
      ...(this.years.value()?.categories ?? []).flatMap((category) =>
        category.years.map((year) => year[this.measure()] ?? 0),
      ),
    ),
  );

  /** The largest categories month by month, stacked; the smaller ones become one "Other" segment. */
  protected readonly chart = computed(() => {
    const report = this.period.value();
    const months = report?.months ?? [];
    const items = report?.items ?? [];
    const bars: Series[] = items.slice(0, CHARTED).map((item, index) => ({
      name: item.text,
      values: item.monthly,
      color: index,
      stack: 'total',
    }));
    const others = items.slice(CHARTED);
    if (others.length > 0) {
      bars.push({
        name: this.translator.text('reports.otherCategories'),
        values: months.map((_, month) =>
          others.reduce((sum, item) => sum + item.monthly[month], 0),
        ),
        color: CHARTED,
        stack: 'total',
      });
    }
    return this.charts.overMonths(months, bars);
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      this.view();
      this.type();
      this.trail();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    const parentId = this.trail().at(-1)?.id ?? null;
    if (this.view() === 'period') {
      void this.period.load(() => this.insights.categories(from, to, this.type(), parentId));
    } else {
      void this.years.load(() => this.reports.categoryShare(from, to, this.type(), parentId));
    }
  }

  protected choose(type: EntryType): void {
    this.type.set(type);
    this.trail.set([]);
    if (type === 'income' && this.measure() === 'shareOfExpense') this.measure.set('shareOfIncome');
  }

  /** Opens a category to see what it is made of. */
  protected drill(crumb: Crumb): void {
    this.trail.update((trail) => [...trail, crumb]);
  }

  protected climb(depth: number): void {
    this.trail.update((trail) => trail.slice(0, depth));
  }

  protected show(year: CategoryYear): string {
    const value = year[this.measure()];
    if (value == null || value === 0) return '';
    return this.measure().startsWith('share') ? this.fmt.rate(value) : this.fmt.compact(value);
  }

  protected weight(year: CategoryYear): number {
    return Math.min(1, Math.max(0, (year[this.measure()] ?? 0) / this.largest()));
  }

  protected seeEntries(categoryId: number | null | undefined): void {
    const { from, to } = this.range();
    void this.router.navigate(['/search'], {
      queryParams: {
        type: this.type(),
        from,
        to,
        ...(categoryId ? { category: categoryId } : { uncategorized: true }),
      },
    });
  }
}
