import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoDirective } from '@jsverse/transloco';

/** Asks for the name of a workspace: a new one, or the new name of the current one. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoDirective,
  ],
  template: `
    <form *transloco="let t" (ngSubmit)="save()">
      <h2 mat-dialog-title>{{ t(current ? 'workspace.rename' : 'workspace.createTitle') }}</h2>
      <mat-dialog-content class="stack">
        @if (!current) {
          <p class="muted">{{ t('workspace.createLede') }}</p>
        }
        <mat-form-field>
          <mat-label>{{ t('workspace.name') }}</mat-label>
          <input
            matInput
            name="name"
            maxlength="100"
            required
            [ngModel]="name()"
            (ngModelChange)="name.set($event)"
          />
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button matButton type="button" mat-dialog-close>{{ t('common.cancel') }}</button>
        <button matButton="filled" type="submit" [disabled]="!name().trim()">
          {{ t(current ? 'common.save' : 'workspace.create') }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
})
export class WorkspaceNameDialog {
  private readonly reference = inject(MatDialogRef<WorkspaceNameDialog, string>);
  protected readonly current = inject<string | null>(MAT_DIALOG_DATA, { optional: true });
  protected readonly name = signal(this.current ?? '');

  protected save(): void {
    if (this.name().trim()) this.reference.close(this.name().trim());
  }
}
