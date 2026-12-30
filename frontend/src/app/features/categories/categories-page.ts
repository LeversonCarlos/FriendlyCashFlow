import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Params, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { CategoriesApi } from '../../core/api/ledger.api';
import { Category, EntryType } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { ScreenActions } from '../../core/screen-actions';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { RowAction, RowActions } from '../../shared/row-actions';
import { SEARCH_PATH, searchParams } from '../entries/search-link';
import { CategoryDialog, CategoryDraft } from './category-dialog';

/** The names expenses and income are filed under, in a tree: "Moradia" holds "Energia" and "Aluguel". */
@Component({
  selector: 'fcf-categories-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, TranslocoDirective, Icon, RowActions],
  templateUrl: './categories-page.html',
  styles: `
    @use 'styles/viewport';

    .count {
      flex: none;
      font-size: 0.86rem;
      white-space: nowrap;
    }
    .columns {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 16px;
      align-items: start;
    }
    @include viewport.medium-down {
      .columns {
        grid-template-columns: minmax(0, 1fr);
      }
    }
    // Side by side, each list scrolls on its own and the page stays put: walking down the
    // expenses does not take the income out of sight. Stacked, on a phone, the page scrolls.
    @media (min-width: 960px) and (min-height: 540px) {
      .screen-body {
        display: flex;
        flex-direction: column;
        overflow: hidden;
      }
      .page {
        display: flex;
        flex: 1;
        flex-direction: column;
        min-height: 0;
      }
      .columns {
        flex: 1;
        grid-template-rows: minmax(0, 1fr);
        min-height: 0;
      }
      .panel {
        display: flex;
        flex-direction: column;
        max-height: 100%;
        overflow: hidden;
      }
      .panel-head {
        flex: none;
        padding-bottom: 8px;
        border-bottom: 1px solid var(--fcf-line);
      }
      .list {
        flex: 1;
        min-height: 0;
        overflow-y: auto;
        scrollbar-gutter: stable;
      }
    }
    .list > li {
      min-height: 46px;
      padding-block: 3px;
      padding-right: 6px;
    }
    // Each level steps in, with a rule down the side tying children to their parent.
    .name {
      padding-left: calc(var(--level) * 22px);
    }
    .child .name::before {
      display: inline-block;
      width: 10px;
      height: 1px;
      margin-right: 8px;
      background: var(--fcf-line-strong);
      vertical-align: middle;
      content: '';
    }
    .root .name {
      font-weight: 600;
    }
    .row-actions {
      opacity: 0.55;
    }
    li:hover .row-actions,
    li:focus-within .row-actions {
      opacity: 1;
    }
  `,
})
export class CategoriesPage {
  protected readonly fmt = inject(Formatter);
  protected readonly search = SEARCH_PATH;
  private readonly api = inject(CategoriesApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  protected readonly catalog = inject(Catalog);
  protected readonly session = inject(Session);

  protected readonly columns: { type: EntryType; title: string }[] = [
    { type: 'expense', title: 'categories.expenses' },
    { type: 'income', title: 'categories.income' },
  ];

  constructor() {
    if (this.session.canEdit()) {
      inject(ScreenActions).offer([
        {
          icon: 'categories',
          label: 'categories.newExpense',
          run: () => this.edit({ type: 'expense' }),
        },
        {
          icon: 'categories',
          label: 'categories.newIncome',
          run: () => this.edit({ type: 'income' }),
        },
      ]);
    }
  }

  protected readonly actions: RowAction<'child' | 'delete'>[] = [
    { id: 'child', icon: 'plus', label: 'categories.addChild' },
    { id: 'delete', icon: 'delete', label: 'common.delete', danger: true },
  ];

  protected act(action: 'child' | 'delete', type: EntryType, category: Category): void {
    if (action === 'child') this.edit({ type, parentId: category.id });
    else void this.remove(category);
  }

  /** A click on the line. */
  /** Every entry the category ever had. */
  protected entriesOf(category: Category): Params {
    return searchParams({ type: category.type, categoryId: category.id, period: 'everything' });
  }

  protected open(type: EntryType, category: Category): void {
    if (this.session.canEdit()) this.edit({ type, category });
  }

  protected edit(draft: CategoryDraft): void {
    this.dialog
      .open<CategoryDialog, CategoryDraft, boolean>(CategoryDialog, { data: draft, width: '460px' })
      .afterClosed()
      .subscribe((saved) => saved && void this.catalog.reloadCategories());
  }

  protected async remove(category: Category): Promise<void> {
    if (!(await this.confirm.ask('categories.confirmDelete', { name: category.hierarchyText })))
      return;
    try {
      await this.api.remove(category.id);
      await this.catalog.reloadCategories();
      this.notifier.done('categories.deleted');
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
