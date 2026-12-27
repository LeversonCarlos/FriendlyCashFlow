import { Directive, ElementRef, afterNextRender, inject } from '@angular/core';

/** Puts the cursor in a field that appears in answer to a click, such as an inline edit. */
@Directive({ selector: '[fcfAutofocus]' })
export class Autofocus {
  constructor() {
    const element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    afterNextRender(() => element.focus());
  }
}
