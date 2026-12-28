import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** The mark: the lines of a ledger page, the last one in ipê yellow rising like a balance. */
@Component({
  selector: 'fcf-logo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.width.px]': 'size()', '[style.height.px]': 'size()', 'aria-hidden': 'true' },
  styles: ':host { display: inline-flex; flex: none; } svg { width: 100%; height: 100%; }',
  template: `
    <svg viewBox="0 0 48 48" focusable="false">
      <rect width="48" height="48" rx="12" fill="#0b5266" />
      <path
        d="M12 15h24M12 23h15"
        stroke="#ffffff"
        stroke-opacity=".55"
        stroke-width="3"
        stroke-linecap="round"
      />
      <path
        d="M12 34l8-6 6 4 10-10"
        fill="none"
        stroke="#f2b01e"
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
