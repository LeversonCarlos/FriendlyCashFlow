import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatRadioModule } from '@angular/material/radio';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { RecurrencesApi } from '../../core/api/ledger.api';
import { IsoDate, Recurrence } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { DateField } from '../../shared/forms/date-field';
import { Icon } from '../../shared/icon';
import { MoneyInput } from '../../shared/money-input';
import { AccountPicker, CategoryPicker } from '../../shared/pickers/ledger-pickers';

const MAX_OCCURRENCES = 360;
/** What a bill with no end is offered when it is given one: a year more. */
const A_YEAR = 12;

/**
 * Reviewing a series as a whole, from the first occurrence still open: what it is called and
 * worth, the day it falls on, its account and its category, and how long it goes on. More
 * installments, an end for a fixed bill, no end for what used to have one, or an end right now.
 * What was already settled is history, and stays as it is.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatRadioModule,
    TranslocoDirective,
    Icon,
    MoneyInput,
    AccountPicker,
    CategoryPicker,
    DateField,
  ],
  styleUrl: '../entries/entry-dialog.scss',
  styles: `
    .length {
      display: grid;
      gap: 2px;
      margin-top: 18px;
    }
    .length > .label {
      color: var(--fcf-ink-soft);
      font-size: 0.86rem;
    }
    mat-radio-group {
      display: grid;
    }
    // The number of occurrences belongs to the second answer, and hangs under its words.
    .count {
      width: 280px;
      margin: 2px 0 0 40px;
    }
    .effect {
      margin: 16px 0 0;
      color: var(--fcf-ink-soft);
    }
  `,
  template: `
    <form *transloco="let t" (ngSubmit)="save()" novalidate>
      <h2 mat-dialog-title>
        <fcf-icon name="recurrence" />
        {{ t('recurrences.review.title', { name: series.text }) }}
      </h2>

      <mat-dialog-content>
        <div class="form-grid">
          <mat-form-field class="wide">
            <mat-label>{{ t('entries.description') }}</mat-label>
            <input matInput name="text" maxlength="500" required [(ngModel)]="text" />
            <mat-hint [class.critical]="!!fieldError('text')">
              {{ fieldError('text') ?? t('recurrences.review.valueHint') }}
            </mat-hint>
          </mat-form-field>

          <mat-form-field [class.wide]="!series.nextDueDate">
            <mat-label>{{ t('recurrences.review.value') }}</mat-label>
            <input matInput fcfMoney name="value" class="num" required [(ngModel)]="value" />
            @if (fieldError('value'); as error) {
              <mat-hint class="critical">{{ error }}</mat-hint>
            }
          </mat-form-field>

          @if (series.nextDueDate) {
            <fcf-date-field
              required
              [label]="t('recurrences.review.nextDue')"
              [(value)]="dueDate"
              [error]="fieldError('dueDate')"
              (input)="typingDate.set(true)"
            />
          }

          <fcf-account-picker
            class="wide"
            required
            [label]="t('entries.account')"
            [(value)]="accountId"
            [error]="fieldError('accountId')"
          />

          <fcf-category-picker
            class="wide"
            required
            [type]="series.type"
            [label]="t('entries.category')"
            [(value)]="categoryId"
            [error]="fieldError('categoryId')"
          />
        </div>

        <div class="length">
          <span class="label" id="series-length">{{ t('recurrences.review.length') }}</span>
          <mat-radio-group
            name="openEnded"
            aria-labelledby="series-length"
            [ngModel]="openEnded()"
            (ngModelChange)="openEnded.set($event)"
          >
            <mat-radio-button [value]="true">{{ t('recurrences.review.noEnd') }}</mat-radio-button>
            <mat-radio-button [value]="false">{{ t('recurrences.review.ends') }}</mat-radio-button>
          </mat-radio-group>

          @if (!openEnded()) {
            <mat-form-field class="count">
              <mat-label>{{ t('recurrences.review.count') }}</mat-label>
              <input
                matInput
                type="number"
                name="count"
                class="num"
                inputmode="numeric"
                [min]="least"
                [max]="most"
                [(ngModel)]="count"
              />
              <mat-hint [class.critical]="!!fieldError('count')">
                {{ fieldError('count') ?? t('recurrences.review.countHint', { done: made }) }}
              </mat-hint>
            </mat-form-field>
          }
        </div>

        @if (effect(); as words) {
          <p class="effect">{{ words }}</p>
        }
      </mat-dialog-content>

      <mat-dialog-actions>
        @if (series.remaining > 0) {
          <button matButton class="danger" type="button" [disabled]="busy()" (click)="end()">
            <fcf-icon name="close" /> {{ t('recurrences.end') }}
          </button>
        }
        <span class="spacer"></span>
        <button matButton type="button" [mat-dialog-close]="false">
          {{ t('common.cancel') }}
        </button>
        <button
          matButton="filled"
          type="submit"
          [disabled]="busy() || !(changed() || typingDate())"
        >
          {{ t('common.save') }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
})
export class SeriesDialog {
  private readonly reference = inject(MatDialogRef<SeriesDialog, boolean>);
  private readonly api = inject(RecurrencesApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly i18n = inject(TranslocoService);
  private readonly fmt = inject(Formatter);
  protected readonly series = inject<Recurrence>(MAT_DIALOG_DATA);

  /** Occurrences already settled: the series cannot be made shorter than them. */
  protected readonly made = this.series.total - this.series.remaining;
  protected readonly least = Math.max(2, this.made);
  protected readonly most = MAX_OCCURRENCES;

  protected readonly text = signal(this.series.text);
  protected readonly value = signal<number | null>(this.series.value);
  /** The day of the first occurrence still open; a series that is over has none. */
  protected readonly dueDate = signal<IsoDate | null>(this.series.nextDueDate ?? null);
  protected readonly accountId = signal<number | null>(this.series.accountId);
  protected readonly categoryId = signal<number | null>(this.series.categoryId ?? null);
  protected readonly openEnded = signal(this.series.openEnded);
  protected readonly count = signal<number | null>(
    this.series.openEnded ? Math.min(this.made + A_YEAR, MAX_OCCURRENCES) : this.series.total,
  );

  /**
   * A date being typed counts only when the field is left. Saving is offered meanwhile, so that
   * the click that leaves the field is the one that saves.
   */
  protected readonly typingDate = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);

  private readonly newValue = computed(() => {
    const value = this.value();
    return value != null && value !== this.series.value ? value : undefined;
  });
  /** The total to send: 0 stands for "no end"; nothing when the length stays as it is. */
  private readonly newCount = computed(() => {
    if (this.openEnded()) return this.series.openEnded ? undefined : 0;
    const count = this.count();
    return count != null && (this.series.openEnded || count !== this.series.total)
      ? count
      : undefined;
  });
  private readonly newAccount = computed(() => {
    const account = this.accountId();
    return account != null && account !== this.series.accountId ? account : undefined;
  });
  private readonly newCategory = computed(() => {
    const category = this.categoryId();
    return category != null && category !== this.series.categoryId ? category : undefined;
  });
  private readonly newText = computed(() => {
    const text = this.text().trim();
    return text && text !== this.series.text ? text : undefined;
  });
  private readonly newDueDate = computed(() => {
    const date = this.dueDate();
    return date && date !== this.series.nextDueDate ? date : undefined;
  });
  protected readonly changed = computed(
    () =>
      this.newText() !== undefined ||
      this.newDueDate() !== undefined ||
      this.newValue() !== undefined ||
      this.newCount() !== undefined ||
      this.newAccount() !== undefined ||
      this.newCategory() !== undefined,
  );

  /** What saving will do, said before it is done. */
  protected readonly effect = computed(() => {
    const count = this.newCount();
    if (count === undefined) return null;
    if (count === 0) return this.i18n.translate('recurrences.review.willGoOn');
    const open = count - this.made;
    if (open <= 0) return this.i18n.translate('recurrences.review.willEndNow');
    const value = this.value() ?? this.series.value;
    return this.i18n.translate('recurrences.review.willEnd', {
      open,
      value: this.fmt.money(open * value),
    });
  });

  protected async save(): Promise<void> {
    const value = this.value();
    const count = this.count();
    const required = [this.i18n.translate('common.required')];
    if (!value || value <= 0) {
      this.failure.set(new ApiError(400, '', 'validation', { value: required }));
      return;
    }
    const missing = {
      ...(this.text().trim() ? {} : { text: required }),
      ...(this.series.nextDueDate && !this.dueDate() ? { dueDate: required } : {}),
      ...(this.accountId() == null ? { accountId: required } : {}),
      ...(this.categoryId() == null ? { categoryId: required } : {}),
    };
    if (Object.keys(missing).length > 0) {
      this.failure.set(new ApiError(400, '', 'validation', missing));
      return;
    }
    if (!this.changed()) {
      this.reference.close(false);
      return;
    }
    if (!this.openEnded() && (count == null || count < this.least || count > this.most)) {
      const range = this.i18n.translate('recurrences.review.countRange', {
        min: this.least,
        max: this.most,
      });
      this.failure.set(new ApiError(400, '', 'validation', { count: [range] }));
      return;
    }

    this.busy.set(true);
    this.failure.set(null);
    try {
      await this.api.change(this.series.id, {
        count: this.newCount(),
        value: this.newValue(),
        text: this.newText(),
        dueDate: this.newDueDate(),
        accountId: this.newAccount(),
        categoryId: this.newCategory(),
      });
      this.notifier.done('recurrences.review.saved');
      this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  /** Stops the series here: what is still to come and was not paid leaves the ledger. */
  protected async end(): Promise<void> {
    if (!(await this.confirm.ask('recurrences.confirmEnd', { name: this.series.text }))) return;
    this.busy.set(true);
    try {
      await this.api.end(this.series.id);
      this.notifier.done('recurrences.ended');
      this.reference.close(true);
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }
}
