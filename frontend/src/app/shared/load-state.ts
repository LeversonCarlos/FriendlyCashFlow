import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../core/api/api-error';
import { Loadable } from '../core/loadable';
import { Icon } from './icon';

/** What a screen shows while its data is on the way, and when it could not be fetched. */
@Component({
  selector: 'fcf-load-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatProgressBarModule, TranslocoDirective, Icon],
  styles: `
    :host {
      display: block;
      position: relative;
    }
    // On the way it takes no room: what is under it does not move when the data arrives.
    mat-progress-bar {
      position: absolute;
      z-index: 2;
      inset: 0 0 auto;
    }
  `,
  template: `
    <ng-container *transloco="let t">
      @if (of().loading()) {
        <mat-progress-bar mode="indeterminate" [attr.aria-label]="t('common.loading')" />
      }
      @if (of().error(); as error) {
        <div class="empty" role="alert">
          <fcf-icon [name]="offline() ? 'offline' : 'alert'" [size]="28" />
          <h3>{{ t(offline() ? 'errors.offlineTitle' : 'errors.loadTitle') }}</h3>
          <p>{{ message() || t(offline() ? 'errors.offline' : 'errors.unexpected') }}</p>
          <button matButton="outlined" type="button" (click)="retry.emit()">
            {{ t('common.tryAgain') }}
          </button>
        </div>
      }
    </ng-container>
  `,
})
export class LoadState {
  readonly of = input.required<Loadable<unknown>>();
  readonly retry = output<void>();

  private readonly failure = computed(() => {
    const error = this.of().error();
    return error instanceof ApiError ? error : null;
  });
  protected readonly offline = computed(() => this.failure()?.offline ?? false);
  protected readonly message = computed(() => (this.offline() ? '' : this.failure()?.message));
}
