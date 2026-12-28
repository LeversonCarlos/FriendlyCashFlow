import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { CategoriesApi } from '../../core/api/ledger.api';
import { Category, CategoryInput, EntryType } from '../../core/api/models';
import { Catalog } from '../../core/ledger/catalog';
import { Notifier } from '../../core/notifier';
import { CategoryPicker } from '../../shared/pickers/ledger-pickers';

export interface CategoryDraft {
  type: EntryType;
  /** The category being changed; absent for a new one. */
  category?: Category;
  /** Where a new category starts under. */
  parentId?: number;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    CategoryPicker,
    TranslocoDirective,
  ],
  styles: `
    .hint {
      margin: -6px 0 0;
      color: var(--fcf-ink-soft);
      font-size: 0.86rem;
    }
  `,
  template: `
    <form *transloco="let t" (ngSubmit)="save()">
      <h2 mat-dialog-title>
        {{ t(draft.category ? 'categories.editTitle' : 'categories.newTitle.' + draft.type) }}
      </h2>
      <mat-dialog-content class="stack">
        <mat-form-field>
          <mat-label>{{ t('categories.name') }}</mat-label>
          <input matInput name="text" maxlength="100" required [(ngModel)]="text" />
          @if (failure()?.field('text'); as message) {
            <mat-hint class="critical">{{ message }}</mat-hint>
          }
        </mat-form-field>
        <fcf-category-picker
          name="parentId"
          [label]="t('categories.parent')"
          [type]="draft.type"
          [only]="parents()"
          [error]="failure()?.field('parentId') ?? null"
          [(ngModel)]="parentId"
        />
        <p class="hint">{{ t('categories.noParent') }}</p>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button matButton type="button" mat-dialog-close>{{ t('common.cancel') }}</button>
        <button matButton="filled" type="submit" [disabled]="busy() || !text().trim()">
          {{ t('common.save') }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
})
export class CategoryDialog {
  private readonly reference = inject(MatDialogRef<CategoryDialog, boolean>);
  private readonly api = inject(CategoriesApi);
  private readonly catalog = inject(Catalog);
  private readonly notifier = inject(Notifier);
  protected readonly draft = inject<CategoryDraft>(MAT_DIALOG_DATA);

  protected readonly text = signal(this.draft.category?.text ?? '');
  protected readonly parentId = signal<number | null>(
    this.draft.category?.parentId ?? this.draft.parentId ?? null,
  );
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);

  /** A category cannot go under itself or under one of its own descendants. */
  protected readonly parents = computed(() => {
    const own = this.draft.category?.hierarchyText;
    return this.catalog
      .categoriesOf(this.draft.type)
      .filter(
        (candidate) =>
          !own ||
          (candidate.hierarchyText !== own && !candidate.hierarchyText.startsWith(`${own} / `)),
      )
      .map((candidate) => candidate.id);
  });

  protected async save(): Promise<void> {
    const input: CategoryInput = {
      text: this.text().trim(),
      type: this.draft.type,
      parentId: this.parentId(),
    };
    this.busy.set(true);
    this.failure.set(null);
    try {
      if (this.draft.category) await this.api.update(this.draft.category.id, input);
      else await this.api.create(input);
      this.notifier.done('categories.saved');
      this.reference.close(true);
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }
}
