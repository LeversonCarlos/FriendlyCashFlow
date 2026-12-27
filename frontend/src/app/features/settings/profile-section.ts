import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { ProfileApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Notifier } from '../../core/notifier';

/** The person's name and password. */
@Component({
  selector: 'fcf-profile-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslocoDirective],
  styles: `
    form {
      display: grid;
      gap: 14px;
      max-width: 480px;
      margin-bottom: 16px;
      padding: 22px;
    }
    button {
      justify-self: start;
    }
  `,
  template: `
    <ng-container *transloco="let t">
      <form class="panel" (ngSubmit)="rename()">
        <h2>{{ t('settings.profileTitle') }}</h2>
        <mat-form-field>
          <mat-label>{{ t('auth.name') }}</mat-label>
          <input matInput name="name" maxlength="500" required [(ngModel)]="name" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ t('auth.email') }}</mat-label>
          <input matInput name="email" disabled [ngModel]="session.user()?.email" />
          <mat-hint>{{ t('settings.emailHint') }}</mat-hint>
        </mat-form-field>
        <button
          matButton="filled"
          type="submit"
          [disabled]="busy() || !name().trim() || name() === session.user()?.name"
        >
          {{ t('common.save') }}
        </button>
      </form>

      <form class="panel" (ngSubmit)="changePassword()">
        <h2>{{ t('settings.passwordTitle') }}</h2>
        <p class="muted">{{ t('settings.passwordLede') }}</p>
        <mat-form-field>
          <mat-label>{{ t('settings.currentPassword') }}</mat-label>
          <input
            matInput
            type="password"
            name="current"
            autocomplete="current-password"
            required
            [(ngModel)]="currentPassword"
          />
          @if (failure()?.field('currentPassword'); as message) {
            <mat-hint class="critical">{{ message }}</mat-hint>
          }
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ t('settings.newPassword') }}</mat-label>
          <input
            matInput
            type="password"
            name="new"
            autocomplete="new-password"
            required
            [(ngModel)]="newPassword"
          />
          <mat-hint [class.critical]="!!failure()?.field('newPassword')">
            {{ failure()?.field('newPassword') ?? t('auth.passwordHint', { min: 8 }) }}
          </mat-hint>
        </mat-form-field>
        <button
          matButton="filled"
          type="submit"
          [disabled]="busy() || !currentPassword() || newPassword().length < 8"
        >
          {{ t('settings.changePassword') }}
        </button>
      </form>
    </ng-container>
  `,
})
export class ProfileSection {
  private readonly api = inject(ProfileApi);
  private readonly notifier = inject(Notifier);
  protected readonly session = inject(Session);

  protected readonly name = signal(this.session.user()?.name ?? '');
  protected readonly currentPassword = signal('');
  protected readonly newPassword = signal('');
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);

  protected async rename(): Promise<void> {
    this.busy.set(true);
    try {
      this.session.refreshUser(await this.api.rename(this.name().trim()));
      this.notifier.done('settings.profileSaved');
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async changePassword(): Promise<void> {
    this.busy.set(true);
    this.failure.set(null);
    try {
      await this.api.changePassword(this.currentPassword(), this.newPassword());
      // Changing the password ends every session; this one starts again with the new password.
      await this.session.signIn(this.session.user()!.email, this.newPassword());
      this.currentPassword.set('');
      this.newPassword.set('');
      this.notifier.done('settings.passwordChanged');
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) this.failure.set(error);
      else this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }
}
