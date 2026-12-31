import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  booleanAttribute,
  contentChild,
  inject,
  input,
} from '@angular/core';
import { Viewport } from '../core/viewport';
import { Drop } from './drop';
import { Icon } from './icon';

@Component({
  selector: 'fcf-filter-line',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, Drop, Icon],
  host: { role: 'search', class: 'screen-strip filter-line' },
  styles: `
    .more {
      flex: none;
      margin-left: auto;
      padding-inline: 8px;
    }
  `,
  template: `
    <ng-content />
    @if (viewport.mediumDown()) {
      <button
        #more
        type="button"
        class="bar-control more"
        aria-haspopup="dialog"
        [class.chosen]="narrowed()"
        [attr.aria-expanded]="drop.opened()"
        [attr.aria-label]="label()"
        (click)="drop.toggle()"
      >
        <fcf-icon name="more-vertical" [size]="18" />
      </button>
      <fcf-drop #drop [origin]="more" [label]="label()">
        <div class="filter-stack">
          <ng-container *ngTemplateOutlet="rest()" />
        </div>
      </fcf-drop>
    } @else {
      <ng-container *ngTemplateOutlet="rest()" />
    }
  `,
})
export class FilterLine {
  protected readonly viewport = inject(Viewport);

  readonly label = input.required<string>();
  readonly narrowed = input(false, { transform: booleanAttribute });

  protected readonly rest = contentChild.required(TemplateRef);
}
