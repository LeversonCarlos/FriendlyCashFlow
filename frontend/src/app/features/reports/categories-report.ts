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
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { InsightsApi } from '../../core/api/insights.api';
import {
  CategoryReport,
  CategoryReportItem,
  CategoryReportLine,
  EntryType,
} from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Viewport } from '../../core/viewport';
import { Chart } from '../../shared/charts/chart';
import { Series } from '../../shared/charts/options';
import { Icon } from '../../shared/icon';
import { ChoiceFilter, injectChoices } from '../../shared/pickers/choice';
import { LoadState } from '../../shared/load-state';
import { SEARCH_PATH, searchParams } from '../entries/search-link';
import { Grouping, GroupingPicker, amountIn, groupingOf, slotsOf } from './grouping';
import { ReportCharts } from './report-charts';

/** Lines drawn on their own in the chart; the rest are summed as "Other". */
const CHARTED = 5;
/** Columns that fit side by side with the whole amount in each. */
const ROOMY = 5;

interface Crumb {
  id: number;
  text: string;
  /** It has no subcategories: what is inside it are the descriptions. */
  last: boolean;
}

/**
 * Where the money went and where it came from, and what changed against the period right before:
 * by category, opening one level at a time down to the descriptions, or by description across
 * all of them. Put together by year or by month of the year, the table has a column for each.
 */
@Component({
  selector: 'fcf-categories-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    MatButtonModule,
    MatSortModule,
    MatTooltipModule,
    TranslocoDirective,
    Chart,
    ChoiceFilter,
    GroupingPicker,
    Icon,
    LoadState,
  ],
  styles: `
    .meter {
      width: min(160px, 100%);
      height: 6px;
      margin-top: 6px;
    }
    td .note {
      display: block;
    }
    td.act {
      width: 40px;
      padding-block: 0;
    }
    // With the arrow before the words, Material lays the heading out in reverse: its start is
    // the right edge, where the figures of the column end.
    th.end {
      --mat-sort-arrow-color: var(--fcf-brand);

      ::ng-deep .mat-sort-header-container {
        justify-content: flex-start;
      }
    }
    .matrix {
      th,
      td {
        white-space: nowrap;
      }
      // Twelve months have to fit side by side without the table sliding sideways.
      th.end,
      td.cell {
        padding-inline: 6px;
        font-size: 0.86rem;
      }
      // The darker the cell, the larger the figure: the trend of a line is seen before it is read.
      td.cell {
        background: color-mix(in srgb, var(--fcf-flow-out) calc(var(--weight) * 42%), transparent);
      }
      &.income td.cell {
        background: color-mix(in srgb, var(--fcf-flow-in) calc(var(--weight) * 42%), transparent);
      }
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <div class="controls together">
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
        @if (!trail().at(-1)?.last) {
          <fcf-choice
            [label]="t('reports.lines.label')"
            [options]="lines()"
            [filters]="false"
            [(value)]="line"
          />
        }
        <fcf-grouping
          [range]="range()"
          [value]="grouping()"
          [words]="short()"
          (chosen)="chosen.set($event)"
        />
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

      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        @if (r.items.length > 0) {
          <fcf-chart [options]="chart()" [label]="t('reports.tabs.categories')" />
          <div class="table-scroll">
            @if (grouping() === 'month') {
              <table
                class="data"
                matSort
                matSortDisableClear
                [matSortActive]="order().active"
                [matSortDirection]="order().direction"
                (matSortChange)="order.set($event)"
              >
                <thead>
                  <tr>
                    <th>{{ t(byDescription() ? 'entries.description' : 'entries.category') }}</th>
                    @if (compared()) {
                      <th class="end wide-only">
                        {{ fmt.period(r.previousFrom, r.previousTo) }}
                      </th>
                    }
                    <th class="end" mat-sort-header="total" start="desc" arrowPosition="before">
                      {{ compared() ? fmt.period(range().from, range().to) : t('common.total') }}
                    </th>
                    @if (compared()) {
                      <th class="end" mat-sort-header="change" start="desc" arrowPosition="before">
                        {{ t('reports.difference') }}
                      </th>
                      <th class="end beyond-phone"></th>
                    }
                    <th class="end beyond-phone">{{ t('reports.share') }}</th>
                    <th class="end beyond-phone">{{ t('reports.monthlyAverage') }}</th>
                    @if (byDescription() && r.months.length > 1) {
                      <th class="end beyond-phone">{{ t('reports.monthsPresent') }}</th>
                    }
                    <th class="beyond-phone"></th>
                  </tr>
                </thead>
                <tbody>
                  @for (item of ordered(); track item.text + item.categoryId) {
                    <tr>
                      <td>
                        @if (opens(item)) {
                          <button type="button" class="drill" (click)="drill(item)">
                            {{ item.text }} <fcf-icon name="chevron-right" [size]="14" />
                          </button>
                        } @else {
                          {{ item.text }}
                        }
                        @if (item.categoryText) {
                          <span class="note">{{ item.categoryText }}</span>
                        }
                        @if (!byDescription()) {
                          <div class="meter" [class.income]="type() === 'income'">
                            <span [style.width.%]="(item.share / largestShare()) * 100"></span>
                          </div>
                        }
                      </td>
                      @if (compared()) {
                        <td class="end num muted wide-only">{{ fmt.tight(item.previous) }}</td>
                      }
                      <td class="end num">{{ fmt.tight(item.total) }}</td>
                      @if (compared()) {
                        <td class="end num">{{ fmt.tightSigned(change(item)) }}</td>
                        <td class="end num delta beyond-phone" [class]="tone(change(item))">
                          {{
                            item.previous > 0
                              ? fmt.change(change(item) / item.previous)
                              : t('reports.newInPeriod')
                          }}
                        </td>
                      }
                      <td class="end num beyond-phone">{{ fmt.rate(item.share) }}</td>
                      <td class="end num beyond-phone">{{ fmt.tight(item.monthlyAverage) }}</td>
                      @if (byDescription() && r.months.length > 1) {
                        <td class="end num beyond-phone">
                          {{ present(item) }}/{{ r.months.length }}
                        </td>
                      }
                      <td class="end act beyond-phone">
                        @if (!isRest(item)) {
                          <button
                            matIconButton
                            type="button"
                            [matTooltip]="t('reports.seeEntries')"
                            [attr.aria-label]="t('reports.seeEntries')"
                            (click)="seeEntries(item)"
                          >
                            <fcf-icon name="search" />
                          </button>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
                <tfoot>
                  <tr>
                    <td>{{ t('common.total') }}</td>
                    @if (compared()) {
                      <td class="end num wide-only">{{ fmt.tight(r.previousTotal) }}</td>
                    }
                    <td class="end num">{{ fmt.tight(r.total) }}</td>
                    @if (compared()) {
                      <td class="end num">{{ fmt.tightSigned(r.total - r.previousTotal) }}</td>
                      <td
                        class="end num delta beyond-phone"
                        [class]="tone(r.total - r.previousTotal)"
                      >
                        {{ fmt.change((r.total - r.previousTotal) / r.previousTotal) }}
                      </td>
                    }
                    <td
                      class="beyond-phone"
                      [attr.colspan]="byDescription() && r.months.length > 1 ? 4 : 3"
                    ></td>
                  </tr>
                </tfoot>
              </table>
            } @else {
              <table class="data matrix" [class.income]="type() === 'income'">
                <thead>
                  <tr>
                    <th>{{ t(byDescription() ? 'entries.description' : 'entries.category') }}</th>
                    @for (slot of slots(); track slot.key) {
                      <th class="end">{{ charts.shortNameOf(slot, r.months) }}</th>
                    }
                  </tr>
                </thead>
                <tbody>
                  @for (line of matrix(); track line.item.text + line.item.categoryId) {
                    <tr>
                      <td>
                        @if (opens(line.item)) {
                          <button type="button" class="drill" (click)="drill(line.item)">
                            {{ line.item.text }} <fcf-icon name="chevron-right" [size]="14" />
                          </button>
                        } @else {
                          {{ line.item.text }}
                        }
                      </td>
                      @for (amount of line.amounts; track $index) {
                        <td class="end num cell" [style.--weight]="amount / largestAmount()">
                          {{ amount ? inCell(amount) : '' }}
                        </td>
                      }
                    </tr>
                  }
                </tbody>
                <tfoot>
                  <tr>
                    <td>{{ t('common.total') }}</td>
                    @for (total of totals(); track $index) {
                      <td class="end num cell">{{ inCell(total) }}</td>
                    }
                  </tr>
                </tfoot>
              </table>
            }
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
  protected readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);
  private readonly viewport = inject(Viewport);

  /** Three choices on the line of a phone leave room for one word each. */
  protected readonly short = computed(() =>
    this.viewport.phone() ? 'reports.short.' : 'reports.',
  );

  readonly range = input.required<DateRange>();
  /** The grouping the person asked for, kept from one report to the other. */
  readonly chosen = model<Grouping | null>(null);
  protected readonly grouping = computed(() => groupingOf(this.range(), this.chosen()));

  protected readonly type = signal<EntryType>('expense');
  protected readonly line = signal<CategoryReportLine>('category');
  private readonly choices = injectChoices();
  protected readonly lines = computed(() =>
    this.choices<CategoryReportLine>([
      ['category', this.short() + 'lines.category'],
      ['description', this.short() + 'lines.description'],
    ]),
  );
  protected readonly trail = signal<Crumb[]>([]);
  protected readonly order = signal<Sort>({ active: 'total', direction: 'desc' });
  /** Inside a category with nothing under it there are only descriptions to show. */
  protected readonly byDescription = computed(
    () => this.line() === 'description' || !!this.trail().at(-1)?.last,
  );

  protected readonly data = new Loadable<CategoryReport>();
  private readonly items = computed(() => this.data.value()?.items ?? []);
  /** With nothing recorded in the period before, there is no change to speak of. */
  protected readonly compared = computed(() => (this.data.value()?.previousTotal ?? 0) > 0);
  protected readonly largestShare = computed(() =>
    Math.max(0.0001, ...this.items().map((item) => item.share)),
  );
  protected readonly ordered = computed(() => {
    const { active, direction } = this.order();
    const sign = direction === 'asc' ? 1 : -1;
    const by = (item: CategoryReportItem) => (active === 'change' ? this.change(item) : item.total);
    return [...this.items()].sort((a, b) => {
      // What adds up the smaller ones closes the list, whatever the order.
      if (this.isRest(a) !== this.isRest(b)) return this.isRest(a) ? 1 : -1;
      return sign * (by(a) - by(b));
    });
  });

  protected readonly slots = computed(() => {
    const report = this.data.value();
    return report
      ? slotsOf(report.months, this.grouping(), { from: report.averageFrom, to: report.averageTo })
      : [];
  });
  protected readonly matrix = computed(() =>
    this.items()
      .filter((item) => item.total > 0)
      .map((item) => ({ item, amounts: this.amounts(item) })),
  );
  protected readonly largestAmount = computed(() =>
    Math.max(0.0001, ...this.matrix().flatMap((line) => line.amounts)),
  );

  protected readonly totals = computed(() =>
    this.slots().map((_, at) => this.matrix().reduce((sum, line) => sum + line.amounts[at], 0)),
  );

  /** The largest lines, stacked; the smaller ones become one "Other" segment. */
  protected readonly chart = computed(() => {
    const months = this.data.value()?.months ?? [];
    const named = this.items().filter((item) => !this.isRest(item));
    const drawn = named.slice(0, CHARTED).filter((item) => item.total > 0);
    const others = this.items().filter((item) => !drawn.includes(item) && item.total > 0);
    const bars: Series[] = drawn.map((item, index) => ({
      name: item.text,
      values: this.amounts(item),
      color: index,
      stack: 'total',
    }));
    if (others.length > 0) {
      const amounts = others.map((item) => this.amounts(item));
      bars.push({
        name: this.translator.text(
          this.byDescription() ? 'reports.otherDescriptions' : 'reports.otherCategories',
        ),
        values: this.slots().map((_, at) => amounts.reduce((sum, line) => sum + line[at], 0)),
        color: CHARTED,
        stack: 'total',
      });
    }
    return this.charts.over(
      this.slots().map((slot) => this.charts.shortNameOf(slot, months)),
      bars,
    );
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      this.type();
      this.trail();
      this.byDescription();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    const parentId = this.trail().at(-1)?.id ?? null;
    const by = this.byDescription() ? 'description' : 'category';
    void this.data.load(() => this.insights.categories(from, to, this.type(), parentId, by));
  }

  protected choose(type: EntryType): void {
    this.type.set(type);
    this.trail.set([]);
  }

  /** Every category opens: into its subcategories, or into the descriptions recorded under it. */
  protected opens(item: CategoryReportItem): boolean {
    return (
      !this.byDescription() && !!item.categoryId && item.categoryId !== this.trail().at(-1)?.id
    );
  }

  protected drill(item: CategoryReportItem): void {
    const crumb = { id: item.categoryId!, text: item.text, last: !item.hasChildren };
    this.trail.update((trail) => [...trail, crumb]);
  }

  protected climb(depth: number): void {
    this.trail.update((trail) => trail.slice(0, depth));
  }

  protected change(item: CategoryReportItem): number {
    return item.total - item.previous;
  }

  /** More income is good news and more expense is not: the same arrow, the opposite colour. */
  protected tone(change: number): string {
    if (Math.abs(change) < 0.005) return '';
    return change > 0 === (this.type() === 'income') ? 'better' : 'worse';
  }

  /** In how many months of the period it was recorded: what comes back every month stands out. */
  protected present(item: CategoryReportItem): number {
    return item.monthly.filter((amount) => amount > 0).length;
  }

  /** Whole amounts while the columns are few; rounded when they would not fit side by side. */
  protected inCell(amount: number): string {
    return this.slots().length > ROOMY ? this.fmt.compact(amount) : this.fmt.tight(amount);
  }

  /** The line that adds up the descriptions not listed on their own. */
  protected isRest(item: CategoryReportItem): boolean {
    const report = this.data.value();
    return !!report && report.folded > 0 && item === report.items.at(-1);
  }

  protected seeEntries(item: CategoryReportItem): void {
    const { from, to } = this.range();
    const inside = this.trail().at(-1)?.id;
    void this.router.navigate([SEARCH_PATH], {
      queryParams: searchParams(
        this.byDescription()
          ? { type: this.type(), texts: [item.text], categoryId: inside, from, to }
          : { type: this.type(), categoryId: item.categoryId ?? null, from, to },
      ),
    });
  }

  private amounts(item: CategoryReportItem): number[] {
    return this.slots().map((slot) => amountIn(slot, item.monthly, this.grouping()));
  }
}
