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
import { EntryType } from '../../core/api/models';
import { ComparedCategory, PeriodComparison, ReportsApi } from '../../core/api/reports.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange, justBefore, presetRange, yearsBefore } from '../../core/format/ranges';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { RangePicker } from '../../shared/range-picker';

type Against = 'yearBefore' | 'justBefore' | 'custom';

interface Crumb {
  id: number;
  text: string;
}

/**
 * The period on the bar of the screen against another one: the same months of the year before,
 * the months right before, or any other. It says what grew and what shrank, category by
 * category, starting with what changed the most.
 */
@Component({
  selector: 'fcf-compare-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Icon, LoadState, RangePicker],
  styles: `
    .totals {
      td:first-child {
        font-weight: 500;
      }
    }
    // How far each category moved, drawn from a common middle: growth to the right.
    .swing {
      position: relative;
      width: 140px;
      height: 8px;
      border-radius: 4px;
      background: linear-gradient(var(--fcf-line-strong), var(--fcf-line-strong)) center / 1px 100%
        no-repeat;

      span {
        position: absolute;
        inset-block: 0;
        border-radius: 4px;
        background: var(--fcf-series-1);
      }

      .up {
        left: 50%;
      }

      .down {
        right: 50%;
        background: var(--fcf-series-2);
      }
    }
  `,
  template: `
    <div class="report" *transloco="let t">
      <div class="controls">
        <span class="note">{{ t('reports.compareWith') }}</span>
        <div class="segmented" role="group">
          @for (option of options; track option) {
            <button
              type="button"
              [attr.aria-pressed]="against() === option"
              (click)="against.set(option)"
            >
              {{ t('reports.against.' + option) }}
            </button>
          }
        </div>
        @if (against() === 'custom') {
          <fcf-range-picker [(range)]="custom" />
        }
        <span class="note">{{ periodText(other()) }}</span>
      </div>

      <fcf-load-state [of]="data" (retry)="load()" />
      @if (data.value(); as r) {
        <div class="table-scroll">
          <table class="data totals">
            <thead>
              <tr>
                <th></th>
                <th class="end">{{ periodText(r.a) }}</th>
                <th class="end">{{ periodText(r.b) }}</th>
                <th class="end">{{ t('reports.difference') }}</th>
                <th class="end"></th>
              </tr>
            </thead>
            <tbody>
              <tr>
                <td>{{ t('entries.income') }}</td>
                <td class="end num">{{ fmt.money(r.a.income) }}</td>
                <td class="end num">{{ fmt.money(r.b.income) }}</td>
                <td class="end num">{{ fmt.signed(r.b.income - r.a.income) }}</td>
                <td class="end num delta" [class]="tone(r.b.income - r.a.income, 'income')">
                  {{ fmt.change(ratio(r.b.income, r.a.income)) }}
                </td>
              </tr>
              <tr>
                <td>{{ t('entries.expense') }}</td>
                <td class="end num">{{ fmt.money(r.a.expense) }}</td>
                <td class="end num">{{ fmt.money(r.b.expense) }}</td>
                <td class="end num">{{ fmt.signed(r.b.expense - r.a.expense) }}</td>
                <td class="end num delta" [class]="tone(r.b.expense - r.a.expense, 'expense')">
                  {{ fmt.change(ratio(r.b.expense, r.a.expense)) }}
                </td>
              </tr>
              <tr>
                <td>{{ t('reports.net') }}</td>
                <td class="end num" [class.critical]="r.a.net < 0">{{ fmt.signed(r.a.net) }}</td>
                <td class="end num" [class.critical]="r.b.net < 0">{{ fmt.signed(r.b.net) }}</td>
                <td class="end num delta" [class]="tone(r.b.net - r.a.net, 'income')">
                  {{ fmt.signed(r.b.net - r.a.net) }}
                </td>
                <td></td>
              </tr>
              <tr>
                <td>{{ t('reports.savingsRate') }}</td>
                <td class="end num">{{ fmt.rate(r.a.savingsRate) }}</td>
                <td class="end num">{{ fmt.rate(r.b.savingsRate) }}</td>
                <td colspan="2"></td>
              </tr>
            </tbody>
          </table>
        </div>
        @if (r.a.months !== r.b.months) {
          <p class="note">
            {{ t('reports.unevenPeriods', { a: r.a.months, b: r.b.months }) }}
          </p>
        }

        <div class="controls">
          <h2>{{ t('reports.whatChanged') }}</h2>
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

        <div class="table-scroll">
          <table class="data">
            <thead>
              <tr>
                <th>{{ t('entries.category') }}</th>
                <th class="end">{{ periodText(r.a) }}</th>
                <th class="end">{{ periodText(r.b) }}</th>
                <th class="end">{{ t('reports.difference') }}</th>
                <th></th>
                <th class="end"></th>
              </tr>
            </thead>
            <tbody>
              @for (item of categories(); track item.text) {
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
                  </td>
                  <td class="end num muted">{{ fmt.money(uneven() ? item.aMonthly : item.a) }}</td>
                  <td class="end num">{{ fmt.money(uneven() ? item.bMonthly : item.b) }}</td>
                  <td class="end num">{{ fmt.signed(delta(item)) }}</td>
                  <td>
                    <div class="swing" aria-hidden="true">
                      <span
                        [class.up]="delta(item) > 0"
                        [class.down]="delta(item) < 0"
                        [style.width.%]="(abs(delta(item)) / largest()) * 50"
                      ></span>
                    </div>
                  </td>
                  <td class="end num delta" [class]="tone(delta(item), item.type)">
                    {{ item.a ? fmt.change(item.deltaPercent) : t('reports.newInPeriod') }}
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="6" class="muted">{{ t('reports.emptyTitle') }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class CompareReport {
  private readonly api = inject(ReportsApi);
  private readonly catalog = inject(Catalog);
  protected readonly fmt = inject(Formatter);

  /** The period being looked at; the other one is chosen here. */
  readonly range = input.required<DateRange>();

  protected readonly options: Against[] = ['yearBefore', 'justBefore', 'custom'];
  protected readonly against = signal<Against>('yearBefore');
  protected readonly custom = signal<DateRange>(presetRange('lastYear'));
  protected readonly type = signal<EntryType>('expense');
  protected readonly trail = signal<Crumb[]>([]);
  protected readonly data = new Loadable<PeriodComparison>();

  protected readonly other = computed<DateRange>(() => {
    switch (this.against()) {
      case 'yearBefore':
        return yearsBefore(this.range());
      case 'justBefore':
        return justBefore(this.range());
      case 'custom':
        return this.custom();
    }
  });

  /** Periods of different lengths are compared by what they average per month. */
  protected readonly uneven = computed(() => {
    const report = this.data.value();
    return !!report && report.a.months !== report.b.months;
  });
  protected readonly categories = computed(() =>
    (this.data.value()?.categories ?? []).filter((item) => item.type === this.type()),
  );
  protected readonly largest = computed(() =>
    Math.max(0.01, ...this.categories().map((item) => Math.abs(this.delta(item)))),
  );
  protected readonly abs = Math.abs;

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      this.range();
      this.other();
      this.trail();
      untracked(() => this.load());
    });
  }

  protected load(): void {
    const parentId = this.trail().at(-1)?.id ?? null;
    void this.data.load(() => this.api.compare(this.other(), this.range(), parentId));
  }

  protected choose(type: EntryType): void {
    this.type.set(type);
    this.trail.set([]);
  }

  protected drill(crumb: Crumb): void {
    this.trail.update((trail) => [...trail, crumb]);
  }

  protected climb(depth: number): void {
    this.trail.update((trail) => trail.slice(0, depth));
  }

  protected delta(item: ComparedCategory): number {
    return this.uneven() ? item.bMonthly - item.aMonthly : item.delta;
  }

  protected ratio(now: number, before: number): number | null {
    return before > 0 ? now / before - 1 : null;
  }

  /** More income is good news and more expense is not: the same arrow, the opposite colour. */
  protected tone(delta: number, type: EntryType): string {
    if (Math.abs(delta) < 0.005) return '';
    return delta > 0 === (type === 'income') ? 'better' : 'worse';
  }

  protected periodText({ from, to }: { from: string; to: string }): string {
    return `${this.fmt.date(from)} – ${this.fmt.date(to)}`;
  }
}
