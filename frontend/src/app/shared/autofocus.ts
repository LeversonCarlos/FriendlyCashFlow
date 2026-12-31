import { Directive, ElementRef, afterNextRender, inject } from '@angular/core';

@Directive({ selector: '[fcfAutofocus]' })
export class Autofocus {
  constructor() {
    const element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    afterNextRender(() => element.focus());
  }
}
