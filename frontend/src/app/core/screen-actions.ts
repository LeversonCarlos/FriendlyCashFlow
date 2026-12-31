import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { IconName } from '../shared/icon';

export interface ScreenAction {
  icon: IconName;
  label: string;
  run: () => void;
}

@Injectable({ providedIn: 'root' })
export class ScreenActions {
  private readonly offered = signal<ScreenAction[]>([]);
  readonly actions = this.offered.asReadonly();

  offer(actions: ScreenAction[]): void {
    this.offered.set(actions);
    inject(DestroyRef).onDestroy(() => {
      if (this.offered() === actions) this.offered.set([]);
    });
  }
}
