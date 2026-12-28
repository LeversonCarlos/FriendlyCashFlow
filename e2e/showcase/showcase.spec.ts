import { expect, test, type APIRequestContext, type Browser } from '@playwright/test';
import { mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

/**
 * The pictures of the README. A made-up household is recorded through the API, a year of it, and
 * the screens are photographed in English. Nothing here comes from anybody's real account, so
 * unlike the evidence these pictures are committed (.docs/images).
 *
 *   npm run showcase        with the API and the frontend running, and sign-up open
 */
const OUT = join(__dirname, '..', '..', '.docs', 'images');
const DESKTOP = { width: 1280, height: 800 };
const PHONE = { width: 390, height: 844 };

const person = {
  name: 'Sam Sample',
  email: `sam.${Date.now()}@showcase.test`,
  password: `Show!${Date.now()}`,
};

/** The same household every run: the amounts vary, but always the same way. */
function sequence(seed: number) {
  let state = seed;
  return (low: number, high: number) => {
    state = (state * 1664525 + 1013904223) % 4294967296;
    return Math.round((low + (state / 4294967296) * (high - low)) * 100) / 100;
  };
}

const today = new Date();
const iso = (date: Date) =>
  `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
/** A day of the month that is `back` months before this one. */
const day = (back: number, dayOfMonth: number) =>
  new Date(today.getFullYear(), today.getMonth() - back, dayOfMonth);

interface Entry {
  type: 'expense' | 'income';
  text: string;
  value: number;
  dueDate: string;
  accountId: number;
  categoryId?: number;
  paid: boolean;
  recurrence?: { type: 'monthly'; count: number; splitTotal?: boolean };
}

interface Named {
  id: number;
  text: string;
  parentId?: number | null;
}

async function seed(api: APIRequestContext, token: string) {
  const headers = { Authorization: `Bearer ${token}` };
  const post = async (path: string, data: unknown) => {
    const response = await api.post(`/api/v1/${path}`, { headers, data });
    expect(response.ok(), `${path}: ${await response.text()}`).toBeTruthy();
    return response.json();
  };
  const listed = async (path: string): Promise<Named[]> =>
    (await api.get(`/api/v1/${path}`, { headers })).json();

  // A new workspace starts with two accounts and the usual categories: those are used as they
  // come, and only what this household adds to them is created.
  const accounts = await listed('accounts');
  const categories = await listed('categories');
  const account = async (text: string, type: string, more: object = {}) =>
    accounts.find((known) => known.text === text)?.id ??
    ((await post('accounts', { text, type, ...more })).id as number);
  const category = async (text: string, type: Entry['type'], parentId?: number) =>
    categories.find((known) => known.text === text && (known.parentId ?? undefined) === parentId)
      ?.id ?? ((await post('categories', { text, type, parentId })).id as number);

  const checking = await account('Checking account', 'bank');
  const savings = await account('Savings', 'investment');
  const card = await account('Credit card', 'creditCard', { closingDay: 25, dueDay: 30 });

  const salary = await category('Salary', 'income');
  const otherIncome = await category('Other income', 'income');
  const housing = await category('Housing', 'expense');
  const rent = await category('Rent', 'expense', housing);
  const electricity = await category('Electricity', 'expense', housing);
  const internet = await category('Internet', 'expense', housing);
  const food = await category('Food', 'expense');
  const groceries = await category('Groceries', 'expense', food);
  const restaurants = await category('Restaurants', 'expense', food);
  const transport = await category('Transport', 'expense');
  const fuel = await category('Fuel', 'expense', transport);
  const health = await category('Health', 'expense');
  const education = await category('Education', 'expense');
  const leisure = await category('Leisure', 'expense');

  const amount = sequence(8);
  const entries: Entry[] = [];
  const add = (
    type: Entry['type'],
    text: string,
    value: number,
    date: Date,
    accountId: number,
    categoryId?: number,
    recurrence?: Entry['recurrence'],
  ) =>
    entries.push({
      type,
      text,
      value,
      dueDate: iso(date),
      accountId,
      categoryId,
      paid: date <= today,
      recurrence,
    });

  // What there was before the year the reports look at: it is their opening balance.
  add('income', 'Opening balance', 1800, day(12, 1), checking);
  add('income', 'Opening balance', 6500, day(12, 1), savings);

  for (let back = 11; back >= 0; back--) {
    const now = back === 0;
    const where = now ? card : checking;
    // What repeats is a series from this month on: before it, each month was recorded by hand.
    const repeats = now ? ({ type: 'monthly', count: 0 } as const) : undefined;
    add('income', 'Salary', 4850, day(back, 5), checking, salary, repeats);
    if (back % 3 === 1) {
      add(
        'income',
        'Website for a client',
        amount(600, 1400),
        day(back, 18),
        checking,
        otherIncome,
      );
    }

    add('expense', 'English classes', 240, day(back, 2), checking, education, repeats);
    add('expense', 'Rent', 1650, day(back, 8), checking, rent, repeats);
    add('expense', 'Health plan', 320, day(back, 10), checking, health, repeats);
    add('expense', 'Internet', 59.9, day(back, 15), checking, internet, repeats);
    add('expense', 'Electricity', amount(95, 180), day(back, 12), checking, electricity);

    for (const weekDay of [3, 10, 17, 24]) {
      add('expense', 'Supermarket', amount(150, 240), day(back, weekDay), where, groceries);
    }
    add('expense', 'Lunch with the team', amount(28, 60), day(back, 9), checking, restaurants);
    add('expense', 'Pizza night', amount(35, 80), day(back, 21), where, restaurants);
    add('expense', 'Gas station', amount(140, 190), day(back, 7), checking, fuel);
    add('expense', 'Gas station', amount(140, 190), day(back, 22), checking, fuel);
    if (back % 2 === 0) {
      add('expense', 'Pharmacy', amount(40, 160), day(back, 14), checking, health);
    }
    add('expense', 'Cinema', amount(30, 70), day(back, 19), checking, leisure);
    add('expense', 'Streaming', 15.9, day(back, 20), where, leisure);
    // The holidays: the month the seasonality report is there to show.
    if (day(back, 1).getMonth() === 6) {
      add('expense', 'Summer trip', 1850, day(back, 16), checking, leisure);
    }
  }
  // Bought on the card in ten installments: it shows on the invoices and among the commitments.
  add('expense', 'Laptop', 1890, day(0, 4), card, education, {
    type: 'monthly',
    count: 10,
    splitTotal: true,
  });

  for (let start = 0; start < entries.length; start += 80) {
    await post('entries/batch', { entries: entries.slice(start, start + 80) });
  }
  for (let back = 11; back >= 0; back--) {
    const date = day(back, 6);
    if (date > today) continue;
    await post('transfers', {
      fromAccountId: checking,
      toAccountId: savings,
      value: 400,
      date: iso(date),
    });
  }

  const ceiling = async (categoryId: number, value: number) => {
    const response = await api.put(`/api/v1/budgets/${categoryId}`, { headers, data: { value } });
    expect(response.ok(), await response.text()).toBeTruthy();
  };
  await ceiling(groceries, 800);
  await ceiling(restaurants, 90);
  await ceiling(fuel, 380);
  await ceiling(leisure, 120);
}

/** A window of the given size and colours, already signed in as the made-up person. */
async function open(browser: Browser, viewport: typeof DESKTOP, theme: 'dark' | 'light') {
  const context = await browser.newContext({
    viewport,
    locale: 'en-US',
    colorScheme: theme,
    deviceScaleFactor: viewport === PHONE ? 2 : 1,
  });
  await context.addInitScript(
    (preferences) => localStorage.setItem('fcf.preferences', preferences),
    JSON.stringify({ theme, compactMenu: null }),
  );
  const login = await context.request.post('/api/v1/auth/login', {
    data: { email: person.email, password: person.password },
  });
  expect(login.ok(), await login.text()).toBeTruthy();
  return context.newPage();
}

test('the made-up household is recorded and photographed', async ({ browser, request }) => {
  test.setTimeout(240_000);
  mkdirSync(OUT, { recursive: true });

  // The language of the request is the language the workspace starts in, and gives it its currency.
  const registered = await request.post('/api/v1/auth/register', {
    data: person,
    headers: { 'Accept-Language': 'en-US' },
  });
  expect(registered.ok(), await registered.text()).toBeTruthy();
  await seed(request, (await registered.json()).accessToken);

  const shots: [name: string, path: string, viewport: typeof DESKTOP, theme: 'dark' | 'light'][] = [
    ['home', '/', DESKTOP, 'dark'],
    ['entries', '/entries', DESKTOP, 'light'],
    ['cashflow', '/reports?report=cashflow', DESKTOP, 'dark'],
    ['budget', '/reports?report=budget', DESKTOP, 'light'],
    ['cards', '/cards', DESKTOP, 'dark'],
    ['phone-home', '/', PHONE, 'dark'],
    ['phone-entries', '/entries', PHONE, 'light'],
  ];
  for (const [name, path, viewport, theme] of shots) {
    const page = await open(browser, viewport, theme);
    await page.goto(path);
    await expect(page.locator('.screen-head h1')).toBeVisible();
    await page.waitForLoadState('networkidle');
    // The charts draw themselves in: the picture is taken once they have settled.
    await page.waitForTimeout(1500);
    await page.screenshot({ path: join(OUT, `${name}.png`) });
    await page.context().close();
  }

  await film(browser);
});

/** Pauses long enough for whoever watches the film to read the screen. */
const READ = 1600;

/** Where the frames of the film are kept until `tour.mjs` joins them. */
const FILM = 'test-results/film';

/**
 * A minute of use on a phone, filmed: the home screen, a new expense, the month, the card and a
 * report. The browser hands over each frame as the screen changes, with the moment it was drawn;
 * `tour.mjs` turns them into the animation that opens the README.
 */
async function film(browser: Browser) {
  rmSync(FILM, { recursive: true, force: true });
  mkdirSync(FILM, { recursive: true });
  const context = await browser.newContext({
    viewport: PHONE,
    locale: 'en-US',
    colorScheme: 'dark',
  });
  await context.addInitScript(
    (preferences) => localStorage.setItem('fcf.preferences', preferences),
    JSON.stringify({ theme: 'dark', compactMenu: null }),
  );
  const login = await context.request.post('/api/v1/auth/login', {
    data: { email: person.email, password: person.password },
  });
  expect(login.ok(), await login.text()).toBeTruthy();

  const page = await context.newPage();
  const frames: { file: string; at: number }[] = [];
  const camera = await context.newCDPSession(page);
  camera.on('Page.screencastFrame', (frame) => {
    const file = `${String(frames.length).padStart(5, '0')}.jpg`;
    writeFileSync(join(FILM, file), Buffer.from(frame.data, 'base64'));
    frames.push({ file, at: frame.metadata.timestamp ?? 0 });
    void camera
      .send('Page.screencastFrameAck', { sessionId: frame.sessionId })
      .catch(() => undefined);
  });

  const bar = page.locator('nav.tabbar');
  const settle = async () => {
    await expect(page.locator('.screen-head h1')).toBeVisible();
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(READ);
  };
  /** Slides the list under the finger, a little at a time, the way a thumb does. */
  const slide = async (distance: number) => {
    await page.mouse.move(PHONE.width / 2, PHONE.height / 2);
    const step = distance > 0 ? 40 : -40;
    for (let moved = 0; Math.abs(moved) < Math.abs(distance); moved += step) {
      await page.mouse.wheel(0, step);
      await page.waitForTimeout(45);
    }
    await page.waitForTimeout(READ / 2);
  };

  await page.goto('/');
  await expect(page.locator('.screen-head h1')).toBeVisible();
  await page.waitForLoadState('networkidle');
  // The film starts with the home screen already there, not with the application loading.
  await camera.send('Page.startScreencast', { format: 'jpeg', quality: 90, everyNthFrame: 1 });
  await page.waitForTimeout(READ);
  await slide(420);
  await slide(-420);

  await bar.getByRole('button', { name: 'New entry' }).click();
  await page.waitForTimeout(700);
  await page.getByRole('menuitem', { name: /Expense/ }).click();
  const form = page.getByRole('dialog');
  await expect(form.getByRole('combobox', { name: 'Description' })).toBeFocused();
  await form
    .getByRole('combobox', { name: 'Description' })
    .pressSequentially('Bakery', { delay: 90 });
  await form.getByLabel('Amount').pressSequentially('18.50', { delay: 110 });
  await page.waitForTimeout(900);
  await form.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(form).toBeHidden();
  await page.waitForTimeout(READ);

  await bar.getByRole('link', { name: 'Entries' }).click();
  await settle();
  await slide(520);

  await bar.getByRole('link', { name: 'Cards' }).click();
  await settle();

  await bar.getByRole('button', { name: 'More' }).click();
  await page.waitForTimeout(700);
  await page.getByRole('menuitem', { name: 'Reports' }).click();
  await settle();
  await slide(480);

  await bar.getByRole('link', { name: 'Home' }).click();
  await settle();

  await camera.send('Page.stopScreencast');
  await context.close();

  // Each frame stays on the screen until the next one was drawn; the last one for a moment more.
  const lines = frames.flatMap((frame, index) => [
    `file '${frame.file}'`,
    `duration ${(index + 1 < frames.length ? frames[index + 1].at - frame.at : 1.2).toFixed(3)}`,
  ]);
  writeFileSync(
    join(FILM, 'frames.txt'),
    [...lines, `file '${frames[frames.length - 1].file}'`, ''].join('\n'),
  );
}
