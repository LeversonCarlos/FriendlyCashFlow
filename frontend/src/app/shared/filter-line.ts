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

/**
 * The filters of a screen, always on one line. What is used the most is the content and stays
 * in sight; the other filters come in a template and follow on the line where there is room
 * for them. On a tablet standing up or on a phone there is not: they wait behind the button at
 * the end of the line.
 */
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

  /** What the button that holds the other filters is called. */
  readonly label = input.required<string>();
  /** Whether one of the filters behind the button is narrowing the list. */
  readonly narrowed = input(false, { transform: booleanAttribute });

  protected readonly rest = contentChild.required(TemplateRef);
}
