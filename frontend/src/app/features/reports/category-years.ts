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
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { CategoryShareReport, CategoryYear, ReportsApi } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { ReportCharts } from './report-charts';

type Category = CategoryShareReport['categories'][number];

interface Crumb {
  id: number;
  text: string;
}

/**
 * One expense category followed through the years: what each year cost, in the money of the
 * time or brought to today's, and how much of that year's income it took. The table under the
 * chart has every category, and choosing a line puts it in the chart.
 */
@Component({
  selector: 'fcf-category-years',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatTooltipModule, TranslocoDirective, Chart, Icon, LoadState],
  styles: `
    // The parts of this report sit in the column of the report it belongs to.
    :host {
      display: contents;
    }
    h2 {
      margin: 10px 0 -10px;
      font-size: 1.05rem;
    }
    .picked-name {
      margin-bottom: -10px;
      font-weight: 600;
    }
    .matrix {
      th,
      td {
        white-space: nowrap;
      }
      // Ten years have to fit side by side without the table sliding sideways.
      th.end,
      td.cell {
        padding-inline: 6px;
        font-size: 0.86rem;
      }

      // The darker the cell, the larger the figure: the trend of a line is seen before it is read.
      td.cell {
        background: color-mix(in srgb, var(--fcf-series-1) calc(var(--weight) * 42%), transparent);
      }
      tr.picked td:first-child {
        box-shadow: inset 3px 0 0 var(--fcf-series-1);
        padding-left: 10px;
      }
      .open {
        margin-left: 4px;
        padding: 2px 4px;
        border: 0;
        border-radius: 6px;
        background: none;
        color: var(--fcf-ink-soft);
        vertical-align: middle;
        cursor: pointer;
      }
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <h2>{{ t('reports.categoryYears.title') }}</h2>
      <p class="note">
        {{ t(real() ? 'reports.categoryYears.realNote' : 'reports.categoryYears.nominalNote') }}
      </p>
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
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        @if (chosen(); as category) {
          <p class="picked-name">{{ category.text }}</p>
          <fcf-chart [options]="chart()" [label]="category.text" />
          <p class="note">{{ t('reports.categoryYears.pickHint') }}</p>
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
                @for (line of r.categories; track line.text) {
                  <tr [class.picked]="line === category">
                    <td>
                      <button
                        type="button"
                        class="drill"
                        [attr.aria-pressed]="line === category"
                        (click)="picked.set(line.text)"
                      >
                        {{ line.text }}
                      </button>
                      @if (line.hasChildren && line.categoryId) {
                        <button
                          type="button"
                          class="open"
                          [attr.aria-label]="t('reports.categoryYears.open', { name: line.text })"
                          [matTooltip]="t('reports.categoryYears.open', { name: line.text })"
                          (click)="drill({ id: line.categoryId, text: line.text })"
                        >
                          <fcf-icon name="chevron-right" [size]="14" />
                        </button>
                      }
                    </td>
                    @for (year of line.years; track year.year) {
                      <td class="end num cell" [style.--weight]="weight(year)">
                        {{ show(year) }}
                      </td>
                    }
                  </tr>
                }
              </tbody>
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
    </ng-container>
  `,
})
export class CategoryYears {
  private readonly api = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  /** Whether the figures are brought to today's money: the choice of the report this is part of. */
  readonly real = input(false);

  protected readonly data = new Loadable<CategoryShareReport>();
  protected readonly trail = signal<Crumb[]>([]);
  protected readonly picked = signal<string | null>(null);

  /** The category in the chart: the one chosen in the table, or the largest until one is. */
  protected readonly chosen = computed<Category | undefined>(() => {
    const categories = this.data.value()?.categories ?? [];
    return categories.find((category) => category.text === this.picked()) ?? categories[0];
  });

  /** The largest figure of the table, against which every cell is tinted. */
  private readonly largest = computed(() =>
    Math.max(
      0.0001,
      ...(this.data.value()?.categories ?? []).flatMap((category) =>
        category.years.map((year) => this.value(year)),
      ),
    ),
  );

  protected readonly chart = computed(() => {
    const years = this.chosen()?.years ?? [];
    const real = this.real();
    return this.charts.over(
      years.map((year) => String(year.year)),
      [
        {
          name: this.translator.text(real ? 'reports.real' : 'reports.nominal'),
          values: years.map((year) => this.value(year)),
          color: 0,
        },
      ],
      [],
      {
        marks: real
          ? [
              {
                name: this.translator.text('reports.categoryYears.paidThen'),
                values: years.map((year) => year.amount),
                color: 0,
              },
            ]
          : [],
        sublabels: years.map((year) =>
          year.shareOfIncome ? this.fmt.rate(year.shareOfIncome) : '',
        ),
      },
    );
  });

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      this.trail();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const { from, to } = this.range();
    const parentId = this.trail().at(-1)?.id ?? null;
    void this.data.load(() => this.api.categoryShare(from, to, 'expense', parentId));
  }

  /** Opens a category to follow what it is made of. */
  protected drill(crumb: Crumb): void {
    this.picked.set(null);
    this.trail.update((trail) => [...trail, crumb]);
  }

  protected climb(depth: number): void {
    this.picked.set(null);
    this.trail.update((trail) => trail.slice(0, depth));
  }

  protected show(year: CategoryYear): string {
    const value = this.value(year);
    return value ? this.fmt.compact(value) : '';
  }

  protected weight(year: CategoryYear): number {
    return Math.min(1, Math.max(0, this.value(year) / this.largest()));
  }

  private value(year: CategoryYear): number {
    return (this.real() ? year.real : undefined) ?? year.amount;
  }
}
