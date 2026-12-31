import { expect, test, type Browser } from '@playwright/test';
import { mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { DESKTOP, OUT, PHONE, household, open, visit, type Person } from './household';

/**
 * The pictures and the film of the README, in English and in the dark appearance. Unlike the
 * evidence they are committed (.docs/images): the household in them is made up.
 *
 *   npm run showcase        with the API and the frontend running, and sign-up open
 */
test.describe.configure({ mode: 'serial' });

let person: Person;

test.beforeAll(async ({ request }) => {
  person = await household(request);
});

test('the screens of the README are photographed', async ({ browser }) => {
  test.setTimeout(120_000);
  mkdirSync(OUT, { recursive: true });

  const wide = await open(browser, person, DESKTOP);
  for (const [name, path] of [
    ['home', '/'],
    ['entries', '/entries'],
    ['cards', '/cards'],
    ['cashflow', '/reports?report=cashflow'],
    ['budget', '/reports?report=budget'],
  ]) {
    await visit(wide, path);
    await wide.screenshot({ path: join(OUT, `${name}.png`) });
  }
  await wide.context().close();

  const phone = await open(browser, person, PHONE, { scale: 2 });
  for (const [name, path] of [
    ['phone-home', '/'],
    ['phone-entries', '/entries'],
  ]) {
    await visit(phone, path);
    await phone.screenshot({ path: join(OUT, `${name}.png`) });
  }
  await phone.context().close();
});

test('a minute of use on a phone is filmed', async ({ browser }) => {
  test.setTimeout(120_000);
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
  const page = await open(browser, person, PHONE);
  const context = page.context();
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
