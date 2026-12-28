import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import { CategoryReport, EntryType } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { Series } from '../../shared/charts/options';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

/** Categories drawn on their own in the monthly chart; the rest are summed as "Other". */
const CHARTED = 5;

interface Crumb {
  id: number;
  text: string;
}

/**
 * Where the money went and where it came from, in a period: the categories ranked, and the
 * largest ones month by month. How a category changed over the years is in the yearly report.
 */
@Component({
  selector: 'fcf-categories-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatTooltipModule, TranslocoDirective, Chart, Icon, LoadState],
  styles: `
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
    </div>
  `,
})
export class CategoriesReport {
  private readonly insights = inject(InsightsApi);
  private readonly router = inject(Router);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();

  protected readonly type = signal<EntryType>('expense');
  protected readonly trail = signal<Crumb[]>([]);

  protected readonly period = new Loadable<CategoryReport>();
  protected readonly largestShare = computed(() =>
    Math.max(0.0001, ...(this.period.value()?.items ?? []).map((item) => item.share)),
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
      this.type();
      this.trail();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    const parentId = this.trail().at(-1)?.id ?? null;
    void this.period.load(() => this.insights.categories(from, to, this.type(), parentId));
  }

  protected choose(type: EntryType): void {
    this.type.set(type);
    this.trail.set([]);
  }

  /** Opens a category to see what it is made of. */
  protected drill(crumb: Crumb): void {
    this.trail.update((trail) => [...trail, crumb]);
  }

  protected climb(depth: number): void {
    this.trail.update((trail) => trail.slice(0, depth));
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
