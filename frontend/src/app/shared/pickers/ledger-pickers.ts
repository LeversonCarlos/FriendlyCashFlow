import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  inject,
  input,
  model,
} from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import {
  Account,
  AccountType,
  Category,
  EntryFacets,
  EntryState,
  EntryType,
  NO_CATEGORY,
} from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { ACCOUNT_ICON, ACCOUNT_TYPES } from '../account-types';
import { SignalControl } from '../forms/signal-control';
import { PickerOption } from './option';
import { OptionFilter } from './option-filter';
import { OptionPicker } from './option-picker';

/**
 * The accounts and categories of the workspace as options, written once for the fields of the
 * forms and for the filters of the bars. Inactive accounts are left out; one that is already
 * chosen (an old entry being opened) stays, so that opening never changes what was recorded.
 */
function accountOptions(
  accounts: Account[],
  keep: readonly number[],
  typeName: (type: AccountType) => string,
  money: (value: number) => string,
): PickerOption[] {
  return accounts
    .filter((account) => account.active || keep.includes(account.id))
    .sort(
      (a, b) =>
        ACCOUNT_TYPES.indexOf(a.type) - ACCOUNT_TYPES.indexOf(b.type) ||
        a.text.localeCompare(b.text),
    )
    .map((account) => ({
      id: account.id,
      text: account.text,
      icon: ACCOUNT_ICON[account.type],
      group: typeName(account.type),
      hint: money(account.balance),
    }));
}

const categoryOptions = (categories: Category[]): PickerOption[] =>
  categories.map((category) => ({ id: category.id, text: category.hierarchyText }));

/** The field of a form that picks one account. */
@Component({
  selector: 'fcf-account-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [OptionPicker],
  template: `
    <fcf-option-picker
      [compact]="compact()"
      [options]="options()"
      [value]="value()"
      [label]="label()"
      [required]="required()"
      [disabled]="isDisabled()"
      [errors]="errors"
      [error]="error()"
      (picked)="commit($event)"
      (touched)="markTouched()"
    />
  `,
})
export class AccountPicker extends SignalControl<number> {
  private readonly catalog = inject(Catalog);
  private readonly i18n = inject(TranslocoService);
  private readonly fmt = inject(Formatter);

  /** On the bar of a screen: no label above, the height of the controls beside it. */
  readonly compact = input(false, { transform: booleanAttribute });

  /** An account that cannot be picked here, e.g. the other side of a transfer. */
  readonly except = input<number | null>(null);
  /** Only accounts of these types, e.g. the ones an invoice can be paid from. */
  readonly types = input<AccountType[] | null>(null);

  protected readonly options = computed(() => {
    const value = this.value();
    const types = this.types();
    const accounts = this.catalog
      .accounts()
      .filter((account) => account.id !== this.except())
      .filter((account) => !types || types.includes(account.type));
    return accountOptions(
      accounts,
      value === null ? [] : [value],
      (type) => this.i18n.translate(`accountTypes.${type}`),
      (amount) => this.fmt.money(amount),
    );
  });
}

/** The field of a form that picks one category of income or of expense. */
@Component({
  selector: 'fcf-category-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [OptionPicker],
  template: `
    <fcf-option-picker
      clearable
      [compact]="compact()"
      [options]="options()"
      [value]="value()"
      [label]="label()"
      [required]="required()"
      [disabled]="isDisabled()"
      [errors]="errors"
      [error]="error()"
      (picked)="commit($event)"
      (touched)="markTouched()"
    />
  `,
})
export class CategoryPicker extends SignalControl<number> {
  private readonly catalog = inject(Catalog);

  readonly type = input.required<EntryType>();
  /** In a row of a table: no label above, the height of the controls beside it. */
  readonly compact = input(false, { transform: booleanAttribute });
  /** When given, only these can be picked: the ones still without a ceiling, the possible parents. */
  readonly only = input<readonly number[] | null>(null);

  protected readonly options = computed(() => {
    const only = this.only();
    const categories = this.catalog.categoriesOf(this.type());
    return categoryOptions(
      only ? categories.filter((category) => only.includes(category.id)) : categories,
    );
  });
}

/** The filter of a bar that takes any number of accounts. */
@Component({
  selector: 'fcf-account-filter',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [OptionFilter],
  template: `
    <fcf-option-filter
      icon="wallet"
      [options]="options()"
      [(value)]="value"
      [column]="column()"
      [counts]="counts()"
      [label]="i18n.translate('pickers.accounts')"
      [allLabel]="i18n.translate('pickers.allAccounts')"
      [manyLabel]="many"
    />
  `,
})
export class AccountFilter {
  private readonly catalog = inject(Catalog);
  private readonly fmt = inject(Formatter);
  protected readonly i18n = inject(TranslocoService);

  readonly value = model<number[]>([]);
  /** When given, the filter is the heading of a column of a list, with this as its name. */
  readonly column = input<string | null>(null);
  /** How the lines being filtered are spread; with it, only the accounts that have lines are listed. */
  readonly facets = input<EntryFacets | null>(null);

  protected readonly counts = computed(() => {
    const facets = this.facets();
    return facets ? new Map(facets.accounts.map((facet) => [facet.id, facet.count])) : null;
  });
  protected readonly options = computed(() =>
    accountOptions(
      this.catalog.accounts(),
      // An account closed long ago still has its lines: with the counts at hand, it is listed.
      this.facets() ? this.catalog.accounts().map((account) => account.id) : this.value(),
      (type) => this.i18n.translate(`accountTypes.${type}`),
      (amount) => this.fmt.money(amount),
    ),
  );
  protected readonly many = (count: number) =>
    this.i18n.translate('pickers.accountsCount', { count });
}

/**
 * The filter of the description column: the descriptions the lines have, to tick. People write
 * the same thing every month ("Mercado", "Aluguel"), so the list is short where it matters.
 */
@Component({
  selector: 'fcf-description-filter',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [OptionFilter],
  template: `
    <fcf-option-filter
      icon="search"
      [options]="options()"
      [value]="ids()"
      (valueChange)="pick($event)"
      [column]="column()"
      [nameless]="nameless()"
      [counts]="counts()"
      [label]="i18n.translate('pickers.descriptions')"
      [allLabel]="i18n.translate('pickers.allDescriptions')"
      [manyLabel]="many"
    />
  `,
})
export class DescriptionFilter {
  protected readonly i18n = inject(TranslocoService);

  readonly value = model<string[]>([]);
  readonly column = input<string | null>(null);
  readonly nameless = input(false, { transform: booleanAttribute });
  readonly facets = input<EntryFacets | null>(null);

  /** What the lines have, in alphabetical order, and what is ticked even if no line has it now. */
  private readonly texts = computed(() => {
    const listed = this.facets()?.texts ?? [];
    const known = new Set(listed.map((item) => item.text));
    const ticked = this.value().filter((text) => !known.has(text));
    return [...listed, ...ticked.map((text) => ({ text, count: 0 }))].sort((a, b) =>
      a.text.localeCompare(b.text),
    );
  });
  // The list of options works with numbers: here a description is its place on the list.
  protected readonly options = computed<PickerOption[]>(() =>
    this.texts().map((item, index) => ({ id: index + 1, text: item.text })),
  );
  protected readonly counts = computed(
    () => new Map(this.texts().map((item, index) => [index + 1, item.count])),
  );
  protected readonly ids = computed(() =>
    this.texts().flatMap((item, index) => (this.value().includes(item.text) ? [index + 1] : [])),
  );
  protected readonly many = (count: number) =>
    this.i18n.translate('pickers.descriptionsCount', { count });

  protected pick(ids: number[]): void {
    const texts = this.texts();
    this.value.set(ids.map((id) => texts[id - 1].text));
  }
}

const PAID = 1;
const PENDING = 2;

/**
 * The filter of the column that says how a line stands: paid, open, or both. It is the heading
 * of a column too narrow for a name, so it is the funnel alone.
 */
@Component({
  selector: 'fcf-state-filter',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [OptionFilter],
  template: `
    <fcf-option-filter
      [few]="true"
      [nameless]="true"
      icon="paid"
      [options]="options()"
      [value]="ids()"
      (valueChange)="pick($event)"
      [column]="i18n.translate('entries.status')"
      [counts]="counts()"
      [label]="i18n.translate('entries.status')"
      [allLabel]="i18n.translate('search.anyStatus')"
      [manyLabel]="many"
    />
  `,
})
export class StateFilter {
  protected readonly i18n = inject(TranslocoService);

  readonly value = model<EntryState>('all');
  readonly facets = input<EntryFacets | null>(null);

  protected readonly options = computed<PickerOption[]>(() => [
    { id: PAID, text: this.i18n.translate('entries.statusPaid'), icon: 'paid' },
    { id: PENDING, text: this.i18n.translate('entries.statusPending'), icon: 'pending' },
  ]);
  protected readonly counts = computed(() => {
    const facets = this.facets();
    return facets
      ? new Map([
          [PAID, facets.paid],
          [PENDING, facets.pending],
        ])
      : null;
  });
  protected readonly ids = computed(() => {
    const value = this.value();
    return value === 'all' ? [] : [value === 'paid' ? PAID : PENDING];
  });
  protected readonly many = () => this.i18n.translate('search.anyStatus');

  /** Both ticked is the same as neither: every line. */
  protected pick(ids: number[]): void {
    this.value.set(ids.length === 1 ? (ids[0] === PAID ? 'paid' : 'pending') : 'all');
  }
}

/** The filter of a bar that takes any number of categories. */
@Component({
  selector: 'fcf-category-filter',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [OptionFilter],
  template: `
    <fcf-option-filter
      icon="categories"
      [options]="options()"
      [(value)]="value"
      [column]="column()"
      [counts]="counts()"
      [label]="i18n.translate('pickers.categories')"
      [allLabel]="i18n.translate('pickers.allCategories')"
      [manyLabel]="many"
    />
  `,
})
export class CategoryFilter {
  private readonly catalog = inject(Catalog);
  protected readonly i18n = inject(TranslocoService);

  readonly value = model<number[]>([]);
  /** Leave empty to offer the categories of income and of expense together. */
  readonly type = input<EntryType | null>(null);
  /** When given, the filter is the heading of a column of a list, with this as its name. */
  readonly column = input<string | null>(null);
  /**
   * How the lines being filtered are spread. With it, only the categories that have lines are
   * listed, and "no category" joins them as one more thing to tick.
   */
  readonly facets = input<EntryFacets | null>(null);

  /** A category answers for its subcategories too, as it does when it filters. */
  protected readonly counts = computed(() => {
    const facets = this.facets();
    if (!facets) return null;
    const own = new Map(facets.categories.map((facet) => [facet.id, facet.count]));
    const categories = [...this.catalog.expenseCategories(), ...this.catalog.incomeCategories()];
    const parents = new Map(categories.map((category) => [category.id, category.parentId]));
    const counts = new Map<number, number>([[NO_CATEGORY, facets.uncategorized]]);
    for (const [id, count] of own) {
      for (let at: number | null | undefined = id; at; at = parents.get(at)) {
        counts.set(at, (counts.get(at) ?? 0) + count);
      }
    }
    return counts;
  });

  protected readonly options = computed(() => {
    const type = this.type();
    const none: PickerOption[] = this.facets()
      ? [{ id: NO_CATEGORY, text: this.i18n.translate('pickers.noCategory') }]
      : [];
    if (type) return [...none, ...categoryOptions(this.catalog.categoriesOf(type))];
    return [
      ...none,
      ...categoryOptions(this.catalog.expenseCategories()).map((option) => ({
        ...option,
        group: this.i18n.translate('categories.expenses'),
      })),
      ...categoryOptions(this.catalog.incomeCategories()).map((option) => ({
        ...option,
        group: this.i18n.translate('categories.income'),
      })),
    ];
  });
  protected readonly many = (count: number) =>
    this.i18n.translate('pickers.categoriesCount', { count });
}
