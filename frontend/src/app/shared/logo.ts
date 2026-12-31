import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** The mark: the lines of a ledger page on the yellow of an ipê, the last one rising like a balance. */
@Component({
  selector: 'fcf-logo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.width.px]': 'size()', '[style.height.px]': 'size()', 'aria-hidden': 'true' },
  styles: ':host { display: inline-flex; flex: none; } svg { width: 100%; height: 100%; }',
  template: `
    <svg viewBox="0 0 48 48" focusable="false">
      <rect width="48" height="48" rx="10" fill="#f6c84a" />
      <path
        d="M12 15h24M12 23h15"
        stroke="#1c1a12"
        stroke-opacity=".5"
        stroke-width="3"
        stroke-linecap="round"
      />
      <path
        d="M12 34l8-6 6 4 10-10"
        fill="none"
        stroke="#1c1a12"
        stroke-width="3.5"
        stroke-linecap="round"
        stroke-linejoin="round"
      />
    </svg>
  `,
})
export class Logo {
  readonly size = input(32);
}
