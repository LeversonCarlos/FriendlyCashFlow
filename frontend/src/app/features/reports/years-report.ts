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
import { TranslocoDirective } from '@jsverse/transloco';
import { ReportsApi, YearTotals, YearsReport as Years } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Translator } from '../../core/translator';
import { Chart } from '../../shared/charts/chart';
import { LoadState } from '../../shared/load-state';
import { CategoryYears } from './category-years';
import { ReportCharts } from './report-charts';

interface Row extends YearTotals {
  shown: { income: number; expense: number; net: number };
  /** Change against the year before, when both are whole years. */
  incomeChange: number | null;
  expenseChange: number | null;
}

/**
 * Year against year. Money of ten years ago did not buy what it buys today, so the figures come
 * in today's money, by the consumer price index, whenever the workspace has one; the same
 * choice rules the totals and the category followed below them.
 */
@Component({
  selector: 'fcf-years-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, CategoryYears, Chart, LoadState],
  template: `
    <div class="report" *transloco="let t">
      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <div class="controls">
          <div class="segmented" role="group" [attr.aria-label]="t('reports.money')">
            <button type="button" [attr.aria-pressed]="!inReal()" (click)="real.set(false)">
              {{ t('reports.nominal') }}
            </button>
            <button
              type="button"
              [attr.aria-pressed]="inReal()"
              [disabled]="!r.indexAvailable"
              (click)="real.set(true)"
            >
              {{ t('reports.real') }}
            </button>
          </div>
          <span class="note">
            @if (!r.indexAvailable) {
              {{ t('reports.indexUnavailable') }}
            } @else if (inReal() && r.reference) {
              {{
                t('reports.realNote', { index: r.reference.index, month: fmt.month(r.reference) })
              }}
            } @else {
              {{ t('reports.nominalNote') }}
            }
          </span>
        </div>

        <fcf-chart [options]="chart()" [label]="t('reports.tabs.years')" />

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('common.year') }}</th>
                <th class="end">{{ t('entries.income') }}</th>
                <th class="end">{{ t('reports.versusYearBefore') }}</th>
                <th class="end">{{ t('entries.expense') }}</th>
                <th class="end">{{ t('reports.versusYearBefore') }}</th>
                <th class="end">{{ t('reports.net') }}</th>
                <th class="end">{{ t('reports.savingsRate') }}</th>
                @if (r.reference; as reference) {
                  <th class="end">{{ t('reports.inflation', { index: reference.index }) }}</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.year) {
                <tr>
                  <td>
                    {{ row.year }}
                    @if (row.months < 12) {
                      <span class="note">{{ t('reports.monthsOnly', { count: row.months }) }}</span>
                    }
                  </td>
                  <td class="end num">{{ fmt.money(row.shown.income) }}</td>
                  <td class="end num delta" [class.better]="(row.incomeChange ?? 0) > 0">
                    {{ change(row.incomeChange) }}
                  </td>
                  <td class="end num">{{ fmt.money(row.shown.expense) }}</td>
                  <td class="end num delta" [class.worse]="(row.expenseChange ?? 0) > 0">
                    {{ change(row.expenseChange) }}
                  </td>
                  <td class="end num" [class.critical]="row.shown.net < 0">
                    {{ fmt.signed(row.shown.net) }}
                  </td>
                  <td class="end num">{{ fmt.percent(row.savingsRate) }}</td>
                  @if (r.reference) {
                    <td class="end num muted">{{ fmt.rate(row.inflation) }}</td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>

        <fcf-category-years [range]="range()" [real]="inReal()" />
      }
    </div>
  `,
})
export class YearsReport {
  private readonly api = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  private readonly translator = inject(Translator);
  private readonly charts = inject(ReportCharts);
  protected readonly fmt = inject(Formatter);

  readonly range = input.required<DateRange>();
  protected readonly data = new Loadable<Years>();
  /** What was chosen, if anything was: until then the report opens in today's money. */
  protected readonly real = signal<boolean | null>(null);
  protected readonly inReal = computed(
    () => (this.real() ?? true) && !!this.data.value()?.indexAvailable,
  );

  protected readonly rows = computed<Row[]>(() => {
    const report = this.data.value();
    const real = this.inReal();
    const rows: Row[] = [];
    for (const year of report?.years ?? []) {
      const shown = (real && year.real) || year;
      const before = rows.at(-1);
      const comparable = !!before && before.months === 12 && year.months === 12;
      rows.push({
        ...year,
        shown,
        incomeChange: comparable ? ratio(shown.income, before.shown.income) : null,
        expenseChange: comparable ? ratio(shown.expense, before.shown.expense) : null,
      });
    }
    return rows;
  });

  protected readonly chart = computed(() => {
    const rows = this.rows();
    return this.charts.over(
      rows.map((row) => String(row.year)),
      [
        {
          name: this.translator.text('entries.income'),
          values: rows.map((row) => row.shown.income),
          color: 0,
        },
        {
          name: this.translator.text('entries.expense'),
          values: rows.map((row) => row.shown.expense),
          color: 1,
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
    void this.data.load(() => this.api.years(from, to));
  }

  protected change(value: number | null): string {
    return value === null ? '' : this.fmt.change(value);
  }
}

const ratio = (now: number, before: number) => (before > 0 ? now / before - 1 : null);
