import { Injectable, computed, inject, signal } from '@angular/core';
import { AccountsApi, CategoriesApi } from '../api/ledger.api';
import { Account, Category, EntryType } from '../api/models';

@Injectable({ providedIn: 'root' })
export class Catalog {
  private readonly accountsApi = inject(AccountsApi);
  private readonly categoriesApi = inject(CategoriesApi);
  private readonly revision = signal(0);

  readonly accounts = signal<Account[]>([]);
  readonly categories = signal<Category[]>([]);
  readonly loaded = signal(false);

  readonly activeAccounts = computed(() => this.accounts().filter((account) => account.active));
  readonly expenseCategories = computed(() => this.ofType('expense'));
  readonly incomeCategories = computed(() => this.ofType('income'));

  readonly ledgerRevision = this.revision.asReadonly();

  async load(): Promise<void> {
    await Promise.all([this.reloadAccounts(), this.reloadCategories()]);
    this.loaded.set(true);
  }

  async reload(): Promise<void> {
    this.clear();
    await this.load();
    this.revision.update((value) => value + 1);
  }

  async reloadAccounts(): Promise<void> {
    this.accounts.set(await this.accountsApi.list());
  }

  async reloadCategories(): Promise<void> {
    this.categories.set(await this.categoriesApi.list());
  }

  ledgerChanged(): void {
    this.revision.update((value) => value + 1);
    void this.reloadAccounts();
  }

  clear(): void {
    this.accounts.set([]);
    this.categories.set([]);
    this.loaded.set(false);
  }

  account(id: number | null | undefined): Account | undefined {
    return this.accounts().find((account) => account.id === id);
  }

  category(id: number | null | undefined): Category | undefined {
    return this.categories().find((category) => category.id === id);
  }

  categoriesOf(type: EntryType): Category[] {
    return type === 'income' ? this.incomeCategories() : this.expenseCategories();
  }

  private ofType(type: EntryType): Category[] {
    return this.categories()
      .filter((category) => category.type === type)
      .sort((a, b) => a.hierarchyText.localeCompare(b.hierarchyText));
  }
}
