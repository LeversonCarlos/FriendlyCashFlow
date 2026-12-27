import { expect, test, type Page } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Walks an account that already has data and saves a picture of every screen, under the names
 * the guide (guide.pt-BR.json) refers to. Nothing is saved or changed in the account: dialogs are
 * opened, filled and cancelled.
 */
const email = process.env.FCF_EVIDENCE_EMAIL;
const password = process.env.FCF_EVIDENCE_PASSWORD;
const folder = join(__dirname, '..', 'evidence', 'screens');

test.skip(!email || !password, 'Set FCF_EVIDENCE_EMAIL and FCF_EVIDENCE_PASSWORD to capture.');

let page: Page;

async function settle() {
  await page.waitForLoadState('networkidle');
  // Charts draw themselves in; the picture is taken once they stand still.
  await page.waitForTimeout(1200);
}

async function shot(name: string) {
  await settle();
  await page.screenshot({ path: join(folder, `${name}.png`), animations: 'disabled' });
}

async function open(path: string) {
  await page.goto(path);
  await settle();
}

async function prefer(preferences: { language?: string; theme?: string }) {
  await page.evaluate((chosen) => {
    const stored = JSON.parse(localStorage.getItem('fcf.preferences') ?? '{}');
    localStorage.setItem('fcf.preferences', JSON.stringify({ ...stored, ...chosen }));
  }, preferences);
}

test('every screen of the guide', async ({ browser }) => {
  test.setTimeout(600_000);
  mkdirSync(folder, { recursive: true });
  page = await browser.newPage();

  await test.step('signing in', async () => {
    await open('/sign-in');
    await prefer({ language: 'pt-BR', theme: 'light' });
    await open('/sign-in');
    await shot('entrar');

    await page.getByLabel('E-mail').fill(email!);
    await page.getByLabel('Senha', { exact: true }).fill(password!);
    await page.getByRole('button', { name: 'Entrar', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Olá');
  });

  await test.step('dashboard', async () => {
    await shot('painel');
    await page.getByRole('heading', { name: 'Contas', exact: true }).scrollIntoViewIfNeeded();
    await shot('painel-detalhes');
  });

  await test.step('entries', async () => {
    await open('/entries');
    await shot('extrato');

    await page.keyboard.press('n');
    const entry = page.getByRole('dialog');
    await entry.getByLabel('Descrição').pressSequentially('Merc', { delay: 60 });
    await page.getByRole('option').first().waitFor({ timeout: 5000 }).catch(() => undefined);
    await shot('novo-lancamento');
    await page.keyboard.press('Escape');
    if (await entry.isVisible()) await entry.getByRole('button', { name: 'Cancelar' }).click();
    await expect(entry).toBeHidden();

    await page.getByRole('checkbox', { name: 'Selecionar todos da lista' }).check();
    await shot('selecao');
    await page.getByRole('button', { name: 'Editar em massa' }).click();
    const bulk = page.getByRole('dialog');
    await bulk.getByRole('checkbox', { name: 'Valor' }).check();
    await bulk.getByLabel('Reajuste em %').fill('10');
    await shot('edicao-em-massa');
    await bulk.getByRole('button', { name: 'Cancelar' }).click();
    await expect(bulk).toBeHidden();

    await open('/entries?view=search&text=Mercado');
    await shot('busca');
  });

  await test.step('budget, reports and what repeats', async () => {
    await open('/budget');
    await shot('orcamento');

    await open('/reports');
    await shot('relatorio-fluxo');
    for (const [tab, name] of [
      ['Categorias', 'relatorio-categorias'],
      ['Patrimônio', 'relatorio-patrimonio'],
      ['Compromissos', 'relatorio-compromissos'],
    ]) {
      await page.getByRole('tab', { name: tab }).click();
      await shot(name);
    }

    await open('/recurrences');
    await shot('recorrencias');
  });

  await test.step('registers and import', async () => {
    await open('/accounts');
    await shot('contas');
    await open('/categories');
    await shot('categorias');
    await open('/import');
    await shot('importar');
  });

  await test.step('settings', async () => {
    await open('/settings');
    await shot('preferencias');
    for (const [tab, name] of [
      ['Espaço e pessoas', 'espaco'],
      ['Tokens de API', 'tokens'],
      ['Auditoria', 'auditoria'],
    ]) {
      await page.getByRole('tab', { name: tab }).click();
      await shot(name);
    }
  });

  await test.step('the API reference', async () => {
    await open('/docs');
    await page.waitForTimeout(2500);
    await shot('api');
  });

  await test.step('dark appearance, English and a phone', async () => {
    await open('/');
    await prefer({ theme: 'dark' });
    await open('/');
    await shot('escuro');

    await prefer({ theme: 'light', language: 'en-US' });
    await open('/entries');
    await shot('ingles');

    await prefer({ language: 'pt-BR' });
    await page.setViewportSize({ width: 390, height: 844 });
    await open('/');
    await shot('celular-painel');
    await open('/entries');
    await shot('celular-extrato');
  });

  await page.close();
});
