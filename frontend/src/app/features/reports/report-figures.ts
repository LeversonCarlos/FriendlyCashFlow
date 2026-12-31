import { DestroyRef, Directive, Injectable, TemplateRef, inject, signal } from '@angular/core';

/** The place on the field of the page, under the tabs, where the report in view shows its figures. */
@Injectable()
export class ReportField {
  readonly figures = signal<TemplateRef<unknown> | null>(null);
}

/**
 * The figures that answer the question of a report. They are written in the report, beside the
 * data they come from, and drawn by the page on its field, where every screen has its figures.
 */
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
