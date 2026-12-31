import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  inject,
  input,
  output,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { Viewport } from '../core/viewport';
import { Icon, IconName } from './icon';

export interface RowAction<T extends string = string> {
  id: T;
  icon: IconName;
  label: string;
  danger?: boolean;
}

@Component({
  selector: 'fcf-row-actions',
  host: { '(click)': '$event.stopPropagation()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatMenuModule, MatTooltipModule, TranslocoDirective, Icon],
  styles: `
    :host {
      display: flex;
      flex: none;
      align-items: center;
    }
    .danger {
      color: var(--fcf-critical-ink);
    }
  `,
  template: `
    <ng-container *transloco="let t">
      @if (viewport.phone() || folded()) {
        <button
          matIconButton
          type="button"
          [attr.aria-label]="t('common.actionsOf', { name: about() })"
          [matMenuTriggerFor]="menu"
        >
          <fcf-icon name="more-vertical" />
        </button>
        <mat-menu #menu="matMenu" xPosition="before">
          @for (action of actions(); track action.id) {
            <button
              mat-menu-item
              type="button"
              [class.danger]="action.danger"
              (click)="chosen.emit(action.id)"
            >
              <fcf-icon [name]="action.icon" />{{ t(action.label) }}
            </button>
          }
        </mat-menu>
      } @else {
        @for (action of actions(); track action.id) {
          @if (words()) {
            <button matButton type="button" (click)="chosen.emit(action.id)">
              {{ t(action.label) }}
            </button>
          } @else {
            <button
              matIconButton
              type="button"
              [matTooltip]="t(action.label)"
              [attr.aria-label]="t(action.label) + ': ' + about()"
              (click)="chosen.emit(action.id)"
            >
              <fcf-icon [name]="action.icon" />
            </button>
          }
        }
      }
    </ng-container>
  `,
})
export class RowActions<T extends string = string> {
  protected readonly viewport = inject(Viewport);

  readonly actions = input.required<readonly RowAction<T>[]>();
  readonly about = input.required<string>();
  readonly words = input(false, { transform: booleanAttribute });
  readonly folded = input(false, { transform: booleanAttribute });

  readonly chosen = output<T>();
}
