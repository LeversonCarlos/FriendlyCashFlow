import { expect, test, type Locator, type Page } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { DESKTOP, OUT, PHONE, TABLET, household, open, visit, type Person } from './household';

/**
 * The pictures of the design system (.docs/design-system.md): each piece the screens are made
 * of, as the application draws it, with whatever it opens already open. They are committed with
 * the ones of the README, and come from the same made-up household.
 */
const DESIGN = join(OUT, 'design');
/** The room left around a piece, and the menu of the application, which most pictures leave out. */
const AIR = 16;
const RAIL = 220;

let person: Person;

// A piece that is not where it is looked for fails in seconds, not after the whole budget.
test.use({ actionTimeout: 15_000 });

test.beforeAll(async ({ request }) => {
  mkdirSync(DESIGN, { recursive: true });
  person = await household(request);
});

/** Photographs the part of the window that holds these pieces. */
async function shoot(page: Page, name: string, pieces: Locator[], air = AIR) {
  await page.waitForTimeout(500);
  const boxes = await Promise.all(
    pieces.map(async (piece) => (await piece.boundingBox({ timeout: 15_000 }))!),
  );
  const { width, height } = page.viewportSize()!;
  const x = Math.max(0, Math.min(...boxes.map((box) => box.x)) - air);
  const y = Math.max(0, Math.min(...boxes.map((box) => box.y)) - air);
  const right = Math.min(width, Math.max(...boxes.map((box) => box.x + box.width)) + air);
  const bottom = Math.min(height, Math.max(...boxes.map((box) => box.y + box.height)) + air);
  await page.screenshot({
    path: join(DESIGN, `${name}.png`),
    clip: { x, y, width: right - x, height: bottom - y },
  });
}

/** The screen without the menu, down to a height. */
async function screen(page: Page, name: string, height: number, top = 0) {
  await page.waitForTimeout(500);
  await page.screenshot({
    path: join(DESIGN, `${name}.png`),
    clip: { x: RAIL, y: top, width: DESKTOP.width - RAIL, height },
  });
}

test('the colours are drawn from the tokens', async ({ browser }) => {
  const page = await open(browser, person, { width: 1000, height: 640 }, { scale: 1.5 });
  await visit(page, '/');
  // The values are read from the application, so the picture cannot say what the code does not.
  await page.evaluate(() => {
    const roles = {
      Sheet: ['surface', 'surface-sunken', 'surface-raised', 'line', 'line-strong'],
      Ink: ['ink', 'ink-soft', 'ink-faint'],
      Field: ['field', 'field-ink', 'field-chosen'],
      Touch: ['brand', 'brand-fill', 'brand-soft'],
      Meaning: ['income-ink', 'critical-ink', 'flow-in', 'flow-out', 'critical-fill'],
      Series: Array.from({ length: 8 }, (_, index) => `series-${index + 1}`),
    };
    const probe = document.createElement('i');
    document.body.append(probe);
    const hex = (token: string, scheme: string) => {
      probe.style.cssText = `color-scheme:${scheme};color:var(--fcf-${token})`;
      const [r, g, b] = getComputedStyle(probe).color.match(/\d+/g)!.map(Number);
      return '#' + [r, g, b].map((part) => part.toString(16).padStart(2, '0')).join('');
    };
    const half = (scheme: string, title: string) => `
      <section style="color-scheme:${scheme};background:var(--fcf-surface);color:var(--fcf-ink);padding:22px 26px">
        <h1 style="margin:0 0 6px">${title}</h1>
        ${Object.entries(roles)
          .map(
            ([role, tokens]) => `
              <h2 style="margin:12px 0 6px;font-size:1.05rem">${role}</h2>
              <div style="display:grid;grid-template-columns:repeat(6,1fr);gap:8px">
                ${tokens
                  .map(
                    (token) => `
                      <div style="font-size:10.5px;line-height:1.3">
                        <div style="height:26px;border-radius:4px;border:1px solid var(--fcf-line-strong);background:var(--fcf-${token})"></div>
                        ${token}<br><span style="color:var(--fcf-ink-soft)">${hex(token, scheme)}</span>
                      </div>`,
                  )
                  .join('')}
              </div>`,
          )
          .join('')}
      </section>`;
    document.body.innerHTML = `<div id="palette" style="display:grid;grid-template-columns:1fr 1fr;width:1000px">${half('dark', 'Dark')}${half('light', 'Light')}</div>`;
  });
  await page.locator('#palette').screenshot({ path: join(DESIGN, 'palette.png') });
  await page.context().close();
});

test('the frame of a screen and what is written on it', async ({ browser }) => {
  test.setTimeout(120_000);
  const page = await open(browser, person, DESKTOP, { scale: 1.5 });
  const band = page.locator('.screen-head');

  await visit(page, '/entries');
  await screen(page, 'band', 154);
  await screen(page, 'days', 356, 154);

  await visit(page, '/');
  await screen(page, 'home', 420, 150);

  await visit(page, '/accounts');
  await screen(page, 'sections', 660);

  await visit(page, '/reports?report=categories');
  await screen(page, 'report', 700);

  await page.goto('/entries?m=2031-03');
  await page.locator('.empty').first().waitFor();
  await shoot(page, 'empty', [band, page.locator('.empty').first()], 0);
  await page.context().close();
});

test('what opens over a screen', async ({ browser }) => {
  test.setTimeout(120_000);
  const page = await open(browser, person, DESKTOP, { scale: 1.5 });
  const panel = page.locator('.cdk-overlay-pane').last();

  await visit(page, '/entries');
  await page.locator('fcf-period-picker button').first().click();
  await shoot(page, 'period', [page.locator('.screen-head .tools'), panel]);

  await visit(page, '/reports?report=categories');
  await page.getByRole('button', { name: 'Lines' }).click();
  await shoot(page, 'choice', [page.locator('.controls .segmented').first(), panel]);

  await visit(page, '/search');
  await page.getByRole('button', { name: /^Categories/ }).click();
  await page.locator('.popover .option input').nth(1).check();
  await page.locator('.popover .option input').nth(2).check();
  await page.waitForLoadState('networkidle');
  await screen(page, 'column-filter', 610, 62);

  await page.getByRole('button', { name: 'Done' }).click();
  for (const line of [1, 3, 4]) await page.locator('.line input[type=checkbox]').nth(line).check();
  await screen(page, 'selection', DESKTOP.height);

  await page.locator('.screen-foot .danger').first().click();
  await shoot(page, 'confirm', [page.getByRole('dialog')], 40);

  await visit(page, '/');
  await page.locator('.rail .who').click();
  await shoot(page, 'menu', [page.locator('.rail .who'), panel]);
  await page.context().close();
});

test('forms', async ({ browser }) => {
  test.setTimeout(120_000);
  const page = await open(browser, person, DESKTOP, { scale: 1.5 });
  const form = page.getByRole('dialog');

  await visit(page, '/entries');
  await page.keyboard.press('d');
  await form.getByRole('combobox', { name: 'Description' }).fill('Car insurance');
  await form.getByLabel('Amount').fill('1800.00');
  await form.getByRole('heading').click();
  await form.getByRole('checkbox', { name: 'Already paid' }).check();
  await form.getByRole('checkbox', { name: 'Repeats or is paid in installments' }).check();
  await shoot(page, 'form', [form], 40);

  await visit(page, '/entries');
  await page.keyboard.press('d');
  await expect(form.getByRole('combobox', { name: 'Description' })).toBeFocused();
  await form.getByRole('button', { name: 'Save', exact: true }).click();
  await shoot(page, 'form-required', [form], 40);

  await visit(page, '/accounts');
  await page.locator('li.opens').first().click();
  await form.getByRole('combobox', { name: 'Type' }).click();
  await shoot(page, 'form-list', [form, page.locator('.cdk-overlay-pane').last()], 40);
  await page.context().close();
});

test('the other sizes and the light appearance', async ({ browser }) => {
  test.setTimeout(120_000);
  const whole = (page: Page, name: string) =>
    page.screenshot({ path: join(DESIGN, `${name}.png`) });

  const phone = await open(browser, person, PHONE, { scale: 2 });
  await visit(phone, '/search');
  await phone.locator('fcf-filter-line button').last().click();
  await phone.waitForTimeout(600);
  await whole(phone, 'phone-filters');

  await visit(phone, '/entries');
  await phone.locator('nav.tabbar').getByRole('button', { name: 'New entry' }).click();
  await phone.waitForTimeout(600);
  await whole(phone, 'phone-record');
  await phone.getByRole('menuitem', { name: /Expense/ }).click();
  await phone.waitForTimeout(900);
  await whole(phone, 'phone-form');
  await phone.context().close();

  const tablet = await open(browser, person, TABLET, { scale: 1.5 });
  await visit(tablet, '/entries');
  await whole(tablet, 'tablet');
  await tablet.context().close();

  const light = await open(browser, person, DESKTOP, { theme: 'light' });
  await visit(light, '/');
  await whole(light, 'light');
  await light.context().close();
});
