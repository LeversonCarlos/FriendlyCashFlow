import { signal } from '@angular/core';

export class Loadable<T> {
  private latest = 0;

  readonly value = signal<T | null>(null);
  readonly loading = signal(false);
  readonly error = signal<unknown>(null);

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
