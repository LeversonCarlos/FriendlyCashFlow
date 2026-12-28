import { signal } from '@angular/core';

/** Something fetched from the API: its value, whether it is on its way and whether it failed. */
export class Loadable<T> {
  private latest = 0;

  readonly value = signal<T | null>(null);
  readonly loading = signal(false);
  readonly error = signal<unknown>(null);

  /** Fetches again. When calls overlap, only the answer to the last one is kept. */
  async load(fetch: () => Promise<T>): Promise<void> {
    const ticket = ++this.latest;
    this.loading.set(true);
    try {
      const value = await fetch();
      if (ticket !== this.latest) return;
      this.value.set(value);
      this.error.set(null);
    } catch (error) {
      if (ticket === this.latest) this.error.set(error);
    } finally {
      if (ticket === this.latest) this.loading.set(false);
    }
  }
}
