import { DestroyRef, Directive, Injectable, TemplateRef, inject, signal } from '@angular/core';

@Injectable()
export class ReportField {
  readonly figures = signal<TemplateRef<unknown> | null>(null);
}

@Directive({ selector: 'ng-template[fcfReportFigures]' })
export class ReportFigures {
  constructor() {
    const field = inject(ReportField);
    const own = inject<TemplateRef<unknown>>(TemplateRef);
    field.figures.set(own);
    inject(DestroyRef).onDestroy(() => {
      field.figures.update((shown) => (shown === own ? null : shown));
    });
  }
}
