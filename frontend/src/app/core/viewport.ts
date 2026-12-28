import { BreakpointObserver } from '@angular/cdk/layout';
import { Injectable, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

/** The width below which the screens rearrange for a phone; the same one the styles use. */
const PHONE = '(max-width: 719px)';

/**
 * What kind of window the application is in. The styles handle almost everything on their own;
 * this is for what a style cannot say, such as a calendar that opens as a sheet on a phone.
 */
@Injectable({ providedIn: 'root' })
export class Viewport {
  readonly phone = toSignal(
    inject(BreakpointObserver)
      .observe(PHONE)
      .pipe(map((state) => state.matches)),
    { initialValue: false },
  );
}
