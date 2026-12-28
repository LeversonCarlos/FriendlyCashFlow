import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { CategoriesApi } from '../../core/api/ledger.api';
import { Category, EntryType } from '../../core/api/models';
import { Session } from '../../core/auth/session';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { CategoryDialog, CategoryDraft } from './category-dialog';

/** The names expenses and income are filed under, in a tree: "Moradia" holds "Energia" and "Aluguel". */
@Component({
  selector: 'fcf-categories-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatTooltipModule, TranslocoDirective, Icon],
  templateUrl: './categories-page.html',
  styles: `
    .columns {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 16px;
      align-items: start;
    }
    @media (max-width: 899px) {
      .columns {
        grid-template-columns: minmax(0, 1fr);
      }
    }
    // Side by side, each list scrolls on its own and the page stays put: walking down the
    // expenses does not take the income out of sight. Stacked, on a phone, the page scrolls.
    @media (min-width: 900px) {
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
      display: flex;
      opacity: 0.55;
    }
    li:hover .row-actions,
    li:focus-within .row-actions {
      opacity: 1;
    }
  `,
})
export class CategoriesPage {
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
