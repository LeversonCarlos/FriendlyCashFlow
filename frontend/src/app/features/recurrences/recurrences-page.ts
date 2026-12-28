import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { RecurrencesApi } from '../../core/api/ledger.api';
import { Recurrence } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { today } from '../../core/format/dates';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { SeriesDialog } from './series-dialog';

/** What repeats: fixed bills with no end, and purchases paid in installments. */
@Component({
  selector: 'fcf-recurrences-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink,
    MatButtonModule,
    MatCheckboxModule,
    MatTooltipModule,
    TranslocoDirective,
    Icon,
    LoadState,
  ],
  templateUrl: './recurrences-page.html',
  styles: `
    .panel {
      margin-bottom: 16px;
    }
    .totals {
      display: grid;
      grid-template-columns: repeat(3, minmax(0, 1fr));
    }
    .totals .figure {
      padding: 16px 20px;
      border-left: 1px solid var(--fcf-line);
    }
    .totals .figure:first-child {
      border-left: 0;
    }
    @media (max-width: 599px) {
      .totals {
        grid-template-columns: minmax(0, 1fr);
      }
      .totals .figure {
        border-left: 0;
        border-top: 1px solid var(--fcf-line);
      }
    }
    .amounts {
      display: flex;
      flex-direction: column;
      align-items: flex-end;
      line-height: 1.3;
    }
    .progress {
      width: 90px;
    }
    .row-actions {
      display: flex;
      flex: none;
    }
    .list a.title {
      color: inherit;
      text-decoration: none;
    }
    .list a.title:hover {
      text-decoration: underline;
    }
    @media (max-width: 599px) {
      .progress {
        display: none;
      }
    }
  `,
})
export class RecurrencesPage {
  private readonly api = inject(RecurrencesApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly dialog = inject(MatDialog);
  private readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  protected readonly today = today();
  protected readonly includeEnded = signal(false);
  protected readonly series = new Loadable<Recurrence[]>();

  protected readonly fixed = computed(() =>
    (this.series.value() ?? []).filter((item) => item.openEnded),
  );
  protected readonly installments = computed(() =>
    (this.series.value() ?? []).filter((item) => !item.openEnded),
  );
  protected readonly groups = computed(() => [
    { title: 'recurrences.fixedTitle', hint: 'recurrences.fixedHint', items: this.fixed() },
    {
      title: 'recurrences.installmentsTitle',
      hint: 'recurrences.installmentsHint',
      items: this.installments(),
    },
  ]);

  private readonly activeExpenses = computed(() =>
    (this.series.value() ?? []).filter((item) => item.type === 'expense' && item.remaining > 0),
  );
  protected readonly fixedMonthly = computed(() =>
    this.activeExpenses()
      .filter((item) => item.openEnded)
      .reduce((sum, item) => sum + item.monthlyValue, 0),
  );
  protected readonly installmentsMonthly = computed(() =>
    this.activeExpenses()
      .filter((item) => !item.openEnded)
      .reduce((sum, item) => sum + item.monthlyValue, 0),
  );
  protected readonly installmentsRemaining = computed(() =>
    this.activeExpenses()
      .filter((item) => !item.openEnded)
      .reduce((sum, item) => sum + item.remainingValue, 0),
  );

  constructor() {
    effect(() => {
      this.catalog.ledgerRevision();
      const activeOnly = !this.includeEnded();
      untracked(() => void this.series.load(() => this.api.list(activeOnly)));
    });
  }

  protected reload(): void {
    void this.series.load(() => this.api.list(!this.includeEnded()));
  }

  /** More installments, another value, an end or none: the series as a whole. */
  protected review(item: Recurrence): void {
    this.dialog
      .open<SeriesDialog, Recurrence, boolean>(SeriesDialog, { data: item, width: '460px' })
      .afterClosed()
      .subscribe((saved) => saved && this.catalog.ledgerChanged());
  }

  protected async end(item: Recurrence): Promise<void> {
    if (!(await this.confirm.ask('recurrences.confirmEnd', { name: item.text }))) return;
    try {
      await this.api.end(item.id);
      this.catalog.ledgerChanged();
      this.notifier.done('recurrences.ended');
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
