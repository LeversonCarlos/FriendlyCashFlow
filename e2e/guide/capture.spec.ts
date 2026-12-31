import { expect, test, type Browser, type Page } from '@playwright/test';
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Walks an account that already has data and saves a picture of every screen, under the names
 * the guide (guide.pt-BR.json) refers to. Nothing is saved or changed in the account: forms are
 * opened, filled and cancelled, and the two flows that end in a recording (checking a card
 * statement, undoing a round) are taken only as far as their preview.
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
  await page.screenshot({
    path: join(folder, `${name}.png`),
    animations: 'disabled',
  });
}

async function open(path: string) {
  await page.goto(path);
  await settle();
}

async function useTheme(theme: 'light' | 'dark') {
  await page.evaluate((chosen) => {
    const stored = JSON.parse(localStorage.getItem('fcf.preferences') ?? '{}');
    localStorage.setItem('fcf.preferences', JSON.stringify({ ...stored, theme: chosen }));
  }, theme);
}

async function signIn(tab: Page, button: string) {
  await tab.getByLabel(/^E-?mail$/i).fill(email!);
  await tab.getByLabel(/^(Senha|Password)$/).fill(password!);
  await tab.getByRole('button', { name: button, exact: true }).click();
  await tab.waitForURL((url) => !url.pathname.startsWith('/sign-in'));
}

/** Closes whatever is open on top of the screen without saving it. */
async function dismiss() {
  const dialogs = page.getByRole('dialog');
  await page.keyboard.press('Escape');
  // Esc closes a form unless a list inside it took the key; only then is the button needed.
  const closed = await expect(dialogs)
    .toHaveCount(0, { timeout: 2000 })
    .then(() => true)
    .catch(() => false);
  if (!closed) {
    await dialogs
      .last()
      .getByRole('button', { name: /^(Cancelar|Fechar)$/ })
      .click({ timeout: 3000 })
      .catch(() => undefined);
  }
  await expect(dialogs).toHaveCount(0);
}

test('every screen of the guide', async ({ browser }) => {
  test.setTimeout(900_000);
  mkdirSync(folder, { recursive: true });
  page = await browser.newPage();

  await test.step('signing in', async () => {
    await open('/sign-in');
    await useTheme('light');
    await open('/sign-in');
    await shot('entrar');
    await signIn(page, 'Entrar');
  });

  await test.step('home', async () => {
    await open('/');
    await shot('inicio');

    // The menu folded to its icons, with the tip that names one of them.
    await page.getByRole('button', { name: 'Recolher o menu' }).click();
    await page.getByRole('button', { name: 'Nova receita' }).hover();
    await page
      .getByRole('tooltip')
      .waitFor({ timeout: 3000 })
      .catch(() => undefined);
    await shot('menu-recolhido');
    await page.getByRole('button', { name: 'Expandir o menu' }).click();
  });

  await test.step('statement of the month', async () => {
    await open('/entries');
    await shot('lancamentos');

    await page.locator('fcf-period-picker .bar-control').click();
    await shot('seletor-de-mes');
    await page.keyboard.press('Escape');

    // The headings of description, category and account filter the lines, as in a spreadsheet.
    await page.getByRole('button', { name: /^Contas:/ }).click();
    await shot('filtro-de-contas');
    await page.keyboard.press('Escape');
    await page.getByRole('button', { name: /^Descrições:/ }).click();
    await shot('filtro-de-descricao');
    await page.keyboard.press('Escape');
  });

  await test.step('the three forms', async () => {
    await page.keyboard.press('d');
    const entry = page.getByRole('dialog');
    await shot('nova-despesa-vazia');
    await entry
      .getByRole('combobox', { name: 'Descrição' })
      .pressSequentially('Merc', { delay: 60 });
    await page
      .getByRole('option')
      .first()
      .waitFor({ timeout: 5000 })
      .catch(() => undefined);
    await shot('nova-despesa');
    await page.keyboard.press('Escape');
    await dismiss();

    // Everything the form can show at once: paid, and repeating.
    await page.keyboard.press('d');
    const full = page.getByRole('dialog');
    await full.getByRole('combobox', { name: 'Descrição' }).fill('Seguro do carro');
    await full.getByLabel('Valor').fill('1.800,00');
    await full.getByRole('checkbox', { name: 'Já paguei' }).click();
    await full.getByRole('checkbox', { name: 'Repete ou é parcelado' }).click();
    await full.getByRole('heading').click();
    await shot('nova-despesa-completa');
    await page.keyboard.press('Escape');
    await dismiss();

    await page.keyboard.press('d');
    await page.getByRole('dialog').getByRole('combobox', { name: 'Conta' }).click();
    await shot('seletor-de-conta');
    await page.keyboard.press('Escape');
    await dismiss();

    await page.keyboard.press('t');
    await shot('nova-transferencia');
    await dismiss();
  });

  await test.step('search and changing many at once', async () => {
    await open('/search?text=Mercado');
    await shot('busca');

    // The head of a column filters like a spreadsheet: what has a match, and how many.
    await page.getByRole('button', { name: /^Categorias:/ }).click();
    await shot('busca-filtro-de-coluna');
    await page.keyboard.press('Escape');

    await page.getByRole('checkbox', { name: 'Selecionar todos da lista' }).check();
    await shot('busca-selecao');
    await page.getByRole('button', { name: 'Alterar' }).click();
    const bulk = page.getByRole('dialog');
    await bulk.getByRole('checkbox', { name: 'Valor' }).check();
    await bulk.getByLabel('Reajuste em %').fill('10');
    await shot('edicao-em-massa');
    await dismiss();
  });

  await test.step('cards', async () => {
    // The picture is of an invoice with something to pay: the latest one that has it.
    const pay = page.getByRole('button', { name: 'Pagar fatura' });
    const today = new Date();
    for (let back = 0; back < 6; back++) {
      const month = new Date(today.getFullYear(), today.getMonth() - back, 1);
      await open(
        `/cards?m=${month.getFullYear()}-${String(month.getMonth() + 1).padStart(2, '0')}`,
      );
      if (await pay.isEnabled().catch(() => false)) break;
    }
    await shot('cartoes');

    if (await pay.isEnabled().catch(() => false)) {
      await pay.click();
      await shot('pagar-fatura');
      await dismiss();
    }

    // The statement is written from the invoice itself, less one line and plus another. Reading it
    // only proposes, and the proposal is thrown away.
    const lines = await page.locator('.ledger .line').evaluateAll((rows) =>
      rows.map((row) => ({
        text: row.querySelector('.words')?.textContent?.trim() ?? '',
        value: row.querySelector('.value')?.textContent?.match(/[\d.]+,\d\d/)?.[0] ?? '',
        income: !!row.querySelector('.value.income'),
      })),
    );
    const [year, month] = new URL(page.url()).searchParams.get('m')!.split('-');
    const statement = lines
      .slice(1)
      .map(({ text, value, income }) => `03/${month}/${year} ${text} ${income ? '-' : ''}${value}`);
    statement.push(`05/${month}/${year} POSTO EXEMPLO 180,00`);
    // Due a month before the one on screen: the check asks which one it is.
    const before = new Date(Number(year), Number(month) - 2, 20).toLocaleDateString('pt-BR');
    statement.unshift(`Vencimento ${before}`);

    await page.getByRole('button', { name: 'Conferir fatura' }).click();
    const check = page.getByRole('dialog').first();
    await shot('conferir-fatura');
    await check
      .getByRole('textbox', { name: 'Ou cole aqui o texto da fatura' })
      .fill(statement.join('\n'));
    await check.getByRole('button', { name: 'Ler fatura' }).click();
    await check.getByRole('button', { name: 'Conferir essa' }).waitFor({ timeout: 15_000 });
    await shot('conferir-fatura-outra');
    await check.getByRole('button', { name: 'É esta mesmo' }).click();
    await check.getByRole('columnheader', { name: 'Vai ficar' }).waitFor({ timeout: 15_000 });
    await shot('conferir-fatura-revisao');
    await check.getByRole('button', { name: 'Editar POSTO EXEMPLO' }).click();
    const line = page.getByRole('dialog').last();
    await line.getByRole('button', { name: 'Adicionar regra' }).click();
    await shot('conferir-fatura-regras');
    await line.getByRole('button', { name: 'Cancelar' }).click();
    await expect(page.getByRole('dialog')).toHaveCount(1);
    await check.getByRole('button', { name: 'Cancelar' }).click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
  });

  await test.step('budget and what repeats', async () => {
    await open('/budget');
    await shot('orcamento');
    await open('/recurrences');
    await shot('recorrencias');

    const series = page.locator('li.opens').first();
    if (await series.isVisible().catch(() => false)) {
      await series.click();
      await shot('revisar-serie');
      await dismiss();
    }
  });

  await test.step('reports', async () => {
    await open('/reports');
    await shot('relatorio-fluxo');
    await page.getByRole('button', { name: 'Período' }).click();
    await shot('relatorio-periodo');
    await page.keyboard.press('Escape');

    for (const [report, name] of [
      ['categories', 'relatorio-categorias'],
      ['budget', 'relatorio-orcamento'],
      ['netWorth', 'relatorio-patrimonio'],
      ['commitments', 'relatorio-compromissos'],
    ]) {
      await open(`/reports?report=${report}`);
      await shot(name);
    }

    // Past one year a report can be read by year.
    for (const [report, name] of [
      ['cashflow', 'relatorio-fluxo-por-ano'],
      ['categories', 'relatorio-categorias-por-ano'],
    ]) {
      await open(`/reports?report=${report}`);
      await page.getByRole('button', { name: 'Período' }).click();
      await page.getByRole('button', { name: 'Últimos 3 anos' }).click();
      await page.waitForLoadState('networkidle');
      await page.getByRole('button', { name: 'Agrupar' }).click();
      await page.getByRole('menuitemradio', { name: 'Por ano' }).click();
      await shot(name);
    }
  });

  await test.step('registers and import', async () => {
    await open('/accounts');
    await shot('contas');
    await open('/categories');
    await shot('categorias');
    await open('/settings?section=import');
    await shot('importar');
  });

  await test.step('settings and the audit trail', async () => {
    // The three steps that set the language model, up to where a key would be typed.
    await open('/settings?section=assistant');
    const setUp = page.getByRole('button', { name: 'Configurar' });
    if (await setUp.isVisible().catch(() => false)) {
      await setUp.click();
      await page.getByRole('radio', { name: /Gemini/ }).check();
      await shot('ia-provedor');
      await page.getByRole('button', { name: 'Continuar' }).click();
      await shot('ia-chave');
    }

    for (const [section, name] of [
      ['preferences', 'preferencias'],
      ['workspace', 'espaco'],
      ['tokens', 'tokens'],
      ['assistant', 'ia'],
      ['audit', 'auditoria-rodadas'],
    ]) {
      await open(`/settings?section=${section}`);
      await shot(name);
    }

    const undo = page.getByRole('button', { name: 'Desfazer', exact: true }).first();
    if (await undo.isVisible().catch(() => false)) {
      await undo.click();
      await page.getByRole('dialog').getByText('Serão desfeitas').waitFor({ timeout: 15_000 });
      await shot('auditoria-desfazer');
      await dismiss();
    }

    await page.getByRole('button', { name: 'Registros', exact: true }).click();
    await shot('auditoria-registros');
  });

  await test.step('the API reference', async () => {
    await open('/docs');
    await page.waitForTimeout(2500);
    await shot('api');
  });

  await test.step('dark appearance and a phone', async () => {
    await useTheme('dark');
    await open('/');
    await shot('escuro');
    await open('/entries');
    await shot('escuro-lancamentos');

    await useTheme('light');
    await page.setViewportSize({ width: 390, height: 844 });
    await open('/');
    await shot('celular-inicio');
    await open('/entries');
    await shot('celular-lancamentos');

    // The two menus of the bar at the bottom: what to record, and the rest of the screens.
    const bar = page.getByRole('navigation', { name: 'Navegação principal' }).last();
    await bar.getByRole('button', { name: 'Novo lançamento' }).click();
    await shot('celular-novo');
    await page.keyboard.press('Escape');
    await bar.getByRole('button', { name: 'Mais' }).click();
    await shot('celular-mais');
    await page.keyboard.press('Escape');
  });

  await page.close();
  await inEnglish(browser);
});

/** The language follows the browser, so English is taken with a browser set to it. */
async function inEnglish(browser: Browser) {
  const context = await browser.newContext({
    locale: 'en-US',
    viewport: { width: 1440, height: 900 },
  });
  const tab = await context.newPage();
  await tab.goto('/sign-in');
  await signIn(tab, 'Sign in');
  await tab.goto('/entries');
  await tab.waitForLoadState('networkidle');
  await tab.waitForTimeout(1200);
  await tab.screenshot({
    path: join(folder, 'ingles.png'),
    animations: 'disabled',
  });
  await context.close();
}
