import { Loadable } from './loadable';

/** A promise settled from the outside, to control the order in which answers arrive. */
function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((yes, no) => {
    resolve = yes;
    reject = no;
  });
  return { promise, resolve, reject };
}

describe('Loadable', () => {
  it('tells when it is loading and keeps the value', async () => {
    const loadable = new Loadable<number>();
    const answer = deferred<number>();

    const loading = loadable.load(() => answer.promise);
    expect(loadable.loading()).toBe(true);

    answer.resolve(7);
    await loading;

    expect(loadable.loading()).toBe(false);
    expect(loadable.value()).toBe(7);
    expect(loadable.error()).toBeNull();
  });

  it('keeps the last value on screen when a refresh fails', async () => {
    const loadable = new Loadable<number>();
    await loadable.load(() => Promise.resolve(7));

    await loadable.load(() => Promise.reject(new Error('offline')));

    expect(loadable.value()).toBe(7);
    expect(loadable.error()).toBeInstanceOf(Error);

    await loadable.load(() => Promise.resolve(8));
    expect(loadable.error()).toBeNull();
  });

  it('ignores a slow answer overtaken by a newer request', async () => {
    const loadable = new Loadable<string>();
    const january = deferred<string>();
    const february = deferred<string>();

    const first = loadable.load(() => january.promise);
    const second = loadable.load(() => february.promise);
    february.resolve('february');
    await second;
    january.resolve('january');
    await first;

    expect(loadable.value()).toBe('february');
    expect(loadable.loading()).toBe(false);
  });
});
