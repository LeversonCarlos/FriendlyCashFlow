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

const EDGE = 36;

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
      bottom: 0;
      z-index: 1;
      display: flex;
      align-items: center;
      width: calc(var(--fcf-gutter) + 26px);
      padding: 0 8px;
      border: 0;
      color: inherit;
      cursor: pointer;
    }
    .edge.start {
      left: 0;
      justify-content: flex-start;
      background: linear-gradient(to right, var(--fcf-field) 62%, transparent);
    }
    .edge.end {
      right: 0;
      justify-content: flex-end;
      background: linear-gradient(to left, var(--fcf-field) 62%, transparent);
    }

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

  protected readonly before = signal(false);
  protected readonly after = signal(false);

  constructor() {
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

  protected wheel(event: WheelEvent): void {
    const line = this.line().nativeElement;
    if (line.scrollWidth <= line.clientWidth || Math.abs(event.deltaX) > Math.abs(event.deltaY)) {
      return;
    }
    event.preventDefault();
    line.scrollLeft += event.deltaY;
  }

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
