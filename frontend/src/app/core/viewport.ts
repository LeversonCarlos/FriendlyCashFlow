import { BreakpointObserver } from '@angular/cdk/layout';
import { Injectable, Signal, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

// The same sizes `styles/_viewport.scss` gives the styles.
const PHONE = '(max-width: 599.98px)';
const MEDIUM = '(max-width: 959.98px)';
const STRIP = '(min-width: 600px) and (max-width: 1099.98px)';

/**
 * What kind of window the application is in. The styles handle almost everything on their own;
 * this is for what a style cannot say: a calendar that opens as a sheet, a date written shorter.
 */
@Injectable({ providedIn: 'root' })
export class Viewport {
  private readonly observer = inject(BreakpointObserver);

  /** One column and a bar at the bottom. */
  readonly phone = this.matches(PHONE);
  /** A tablet standing up or less: a line has no room for everything a wide window puts on it. */
  readonly mediumDown = this.matches(MEDIUM);
  /** Wider than a phone, not wide enough for the menu with its words. */
  readonly strip = this.matches(STRIP);

  private matches(query: string): Signal<boolean> {
    return toSignal(this.observer.observe(query).pipe(map((state) => state.matches)), {
      initialValue: this.observer.isMatched(query),
    });
  }
}
