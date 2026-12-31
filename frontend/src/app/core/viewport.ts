import { BreakpointObserver } from '@angular/cdk/layout';
import { Injectable, Signal, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';

const PHONE = '(max-width: 599.98px)';
const MEDIUM = '(max-width: 959.98px)';
const STRIP = '(min-width: 600px) and (max-width: 1099.98px)';

@Injectable({ providedIn: 'root' })
export class Viewport {
  private readonly observer = inject(BreakpointObserver);

  readonly phone = this.matches(PHONE);
  readonly mediumDown = this.matches(MEDIUM);
  readonly strip = this.matches(STRIP);

  private matches(query: string): Signal<boolean> {
    return toSignal(this.observer.observe(query).pipe(map((state) => state.matches)), {
      initialValue: this.observer.isMatched(query),
    });
  }
}
