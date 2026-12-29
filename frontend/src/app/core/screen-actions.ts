import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { IconName } from '../shared/icon';

/** Something the screen in view lets the person add, e.g. an account on the accounts screen. */
export interface ScreenAction {
  icon: IconName;
  /** The key of its name in the dictionary. */
  label: string;
  run: () => void;
}

/**
 * What the screen in view adds, offered by the one button that adds things on a phone: the plus
 * of the bottom bar. A screen says what it has when it opens, and the offer ends with it.
 */
@Injectable({ providedIn: 'root' })
export class ScreenActions {
  private readonly offered = signal<ScreenAction[]>([]);
  readonly actions = this.offered.asReadonly();

  /** Called while a screen is being built: its actions stay on offer until it is left. */
  offer(actions: ScreenAction[]): void {
    this.offered.set(actions);
    inject(DestroyRef).onDestroy(() => {
      if (this.offered() === actions) this.offered.set([]);
    });
  }
}
