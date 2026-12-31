import { ChangeDetectionStrategy, Component, Injectable, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';

interface Question {
  title: string;
  message: string;
  confirm: string;
  cancel: string;
  destructive: boolean;
}

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule],
  styles: `
    .destructive {
      --mat-button-filled-container-color: var(--fcf-critical-fill);
      --mat-button-filled-label-text-color: #fff;
    }
  `,
  template: `
    <h2 mat-dialog-title>{{ question.title }}</h2>
    <mat-dialog-content>{{ question.message }}</mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton type="button" [mat-dialog-close]="false">{{ question.cancel }}</button>
      <button
        matButton="filled"
        type="button"
        [class.destructive]="question.destructive"
        [mat-dialog-close]="true"
      >
        {{ question.confirm }}
      </button>
    </mat-dialog-actions>
  `,
})
class ConfirmDialog {
  protected readonly question = inject<Question>(MAT_DIALOG_DATA);
}

/** Asks before doing what cannot be undone. */
@Injectable({ providedIn: 'root' })
export class Confirm {
  private readonly dialog = inject(MatDialog);
  private readonly i18n = inject(TranslocoService);

  /**
   * @param key Prefix of the translations: `<key>.title`, `<key>.message` and `<key>.confirm`.
   */
  async ask(key: string, params?: Record<string, unknown>, destructive = true): Promise<boolean> {
    const question: Question = {
      title: this.i18n.translate(`${key}.title`, params),
      message: this.i18n.translate(`${key}.message`, params),
      confirm: this.i18n.translate(`${key}.confirm`, params),
      cancel: this.i18n.translate('common.cancel'),
      destructive,
    };
    const answer = await firstValueFrom(
      this.dialog
        .open<ConfirmDialog, Question, boolean>(ConfirmDialog, { data: question, width: '420px' })
        .afterClosed(),
    );
    return answer === true;
  }
}
