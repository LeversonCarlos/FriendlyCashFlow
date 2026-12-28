import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  TemplateRef,
  afterRenderEffect,
  contentChild,
  inject,
  input,
  model,
  signal,
  viewChild,
} from '@angular/core';
import { Icon } from './icon';

/** How close to an edge a tab may sit before it counts as hidden under the arrow of that edge. */
const EDGE = 36;

/**
 * The line of tabs under the title of a screen. When the tabs do not fit, the line slides: by
 * touch on a phone, and on a computer by the wheel, by the arrow keys or by the arrows that
 * appear at the edge that still has tabs beyond it. The tab in use is always brought into view.
 *
 * The text of each tab comes from the template given as content, which receives its key.
 */
@Component({
  selector: 'fcf-tab-line',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, Icon],
  host: { class: 'screen-strip' },
  styles: `
    :host {
      position: relative;
      display: block;
    }
    .edge {
      position: absolute;
      top: 0;
      bottom: 1px;
      z-index: 1;
      display: flex;
      align-items: center;
      width: calc(var(--fcf-gutter) + 26px);
      padding: 0 8px;
      border: 0;
      color: var(--fcf-ink-soft);
      cursor: pointer;
    }
    .edge:hover {
      color: var(--fcf-ink);
    }
    .edge.start {
      left: 0;
      justify-content: flex-start;
      background: linear-gradient(to right, var(--fcf-surface) 62%, transparent);
    }
    .edge.end {
      right: 0;
      justify-content: flex-end;
      background: linear-gradient(to left, var(--fcf-surface) 62%, transparent);
    }

    // A finger slides the line itself: there the edge only fades, to say there is more.
    @media (hover: none) {
      .edge {
        width: 30px;
        pointer-events: none;
      }
      .edge fcf-icon {
        display: none;
      }
    }
  `,
  template: `
    @if (before()) {
      <button type="button" class="edge start" tabindex="-1" aria-hidden="true" (click)="slide(-1)">
        <fcf-icon name="chevron-left" [size]="18" />
      </button>
    }
    <div
      #line
      class="tab-line"
      role="tablist"
      [attr.aria-label]="label()"
      (scroll)="measure()"
      (wheel)="wheel($event)"
      (keydown)="key($event)"
    >
      @for (option of options(); track option) {
        <button
          type="button"
          role="tab"
          [attr.aria-selected]="option === selected()"
          [attr.tabindex]="option === selected() ? 0 : -1"
          (click)="selected.set(option)"
        >
          <ng-container *ngTemplateOutlet="text(); context: { $implicit: option }" />
        </button>
      }
    </div>
    @if (after()) {
      <button type="button" class="edge end" tabindex="-1" aria-hidden="true" (click)="slide(1)">
        <fcf-icon name="chevron-right" [size]="18" />
      </button>
    }
  `,
})
export class TabLine<T extends string> {
  readonly options = input.required<readonly T[]>();
  readonly selected = model.required<T>();
  readonly label = input<string>();

  protected readonly text = contentChild.required<TemplateRef<{ $implicit: T }>>(TemplateRef);
  private readonly line = viewChild.required<ElementRef<HTMLElement>>('line');

  /** Whether there are tabs out of sight before and after what is shown. */
  protected readonly before = signal(false);
  protected readonly after = signal(false);

  constructor() {
    // The room changes with the window, and what the tabs ask for changes when their texts
    // arrive or the language does: both are watched, the line and each of its tabs.
    let resizing: ResizeObserver | undefined;
    inject(DestroyRef).onDestroy(() => resizing?.disconnect());
    afterRenderEffect(() => {
      this.options();
      const line = this.line().nativeElement;
      resizing?.disconnect();
      resizing = new ResizeObserver(() => this.reveal());
      resizing.observe(line);
      line.querySelectorAll('[role=tab]').forEach((tab) => resizing?.observe(tab));
    });
    afterRenderEffect(() => {
      this.selected();
      this.reveal();
    });
  }

  protected measure(): void {
    const line = this.line().nativeElement;
    this.before.set(line.scrollLeft > 1);
    this.after.set(line.scrollLeft + line.clientWidth < line.scrollWidth - 1);
  }

  protected slide(direction: 1 | -1): void {
    const line = this.line().nativeElement;
    line.scrollBy({ left: direction * line.clientWidth * 0.6, behavior: 'smooth' });
  }

  /** The wheel of a mouse only goes up and down; over the line that means along it. */
  protected wheel(event: WheelEvent): void {
    const line = this.line().nativeElement;
    if (line.scrollWidth <= line.clientWidth || Math.abs(event.deltaX) > Math.abs(event.deltaY)) {
      return;
    }
    event.preventDefault();
    line.scrollLeft += event.deltaY;
  }

  /** Arrow keys walk the tabs, as a list of tabs is expected to answer. */
  protected key(event: KeyboardEvent): void {
    const options = this.options();
    const at = options.indexOf(this.selected());
    const to =
      event.key === 'ArrowRight'
        ? Math.min(options.length - 1, at + 1)
        : event.key === 'ArrowLeft'
          ? Math.max(0, at - 1)
          : event.key === 'Home'
            ? 0
            : event.key === 'End'
              ? options.length - 1
              : at;
    if (to === at) {
      return;
    }
    event.preventDefault();
    this.selected.set(options[to]);
    this.line().nativeElement.querySelectorAll<HTMLElement>('[role=tab]')[to]?.focus();
  }

  private reveal(): void {
    const line = this.line().nativeElement;
    const tab = line.querySelector<HTMLElement>('[aria-selected=true]');
    if (tab) {
      const start = tab.offsetLeft - line.offsetLeft;
      if (start - EDGE < line.scrollLeft) {
        line.scrollLeft = start - EDGE;
      } else if (start + tab.offsetWidth + EDGE > line.scrollLeft + line.clientWidth) {
        line.scrollLeft = start + tab.offsetWidth + EDGE - line.clientWidth;
      }
    }
    this.measure();
  }
}
