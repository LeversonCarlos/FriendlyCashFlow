import { expect, test, type Page } from '@playwright/test';

/**
 * What a person does on the first day: opens an account, records what was spent, fixes several
 * entries at once, sets a spending ceiling and hands a token to a program. All data is made up.
 */
test.describe.configure({ mode: 'serial' });

const person = {
  name: 'Ana Teste',
  email: `ana.${Date.now()}@e2e.test`,
  password: `E2e!${Date.now()}`,
};

let page: Page;

test.beforeAll(async ({ browser }) => {
  page = await browser.newPage();
});

test.afterAll(async () => {
  await page.close();
});

async function record(description: string, value: string) {
  await page.keyboard.press('n');
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Descrição').fill(description);
  await dialog.getByLabel('Valor').fill(value);
  await dialog.getByRole('button', { name: 'Salvar', exact: true }).click();
  await expect(dialog).toBeHidden();
}

test('a new person signs up and lands on an empty workspace', async () => {
  await page.goto('/sign-up');
  await page.getByLabel('Nome').fill(person.name);
  await page.getByLabel('E-mail').fill(person.email);
  await page.getByLabel('Senha', { exact: true }).fill(person.password);
  await page.getByRole('button', { name: 'Criar conta' }).click();

  await expect(page.getByRole('heading', { name: 'Olá, Ana' })).toBeVisible();
  await expect(page.getByText('Vamos começar pelo primeiro lançamento')).toBeVisible();
});

test('entries recorded with the keyboard show up in the month statement', async () => {
  await page.goto('/entries');
  await expect(page.getByText('Nada lançado neste mês')).toBeVisible();

  await record('Mercado da semana', '100,00');
  await record('Padaria', '20,00');

  await expect(page.getByText('Mercado da semana')).toBeVisible();
  await expect(page.getByText('Padaria')).toBeVisible();
  await expect(page.getByText('Lançamentos: 2')).toBeVisible();
});

test('several entries are changed in one go', async () => {
  await page.getByRole('checkbox', { name: 'Selecionar todos da lista' }).check();
  const bar = page.getByRole('toolbar', { name: 'Ações para os lançamentos selecionados' });
  await expect(bar.getByText('Selecionados: 2')).toBeVisible();

  await bar.getByRole('button', { name: 'Editar em massa' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('checkbox', { name: 'Valor' }).check();
  await dialog.getByLabel('Reajuste em %').fill('10');
  await dialog.getByRole('button', { name: 'Aplicar a 2 lançamentos' }).click();
  await expect(dialog).toBeHidden();

  // Each value shows twice: on its own line and in the running balance beside it.
  await expect(page.getByText('-R$ 110,00').first()).toBeVisible();
  await expect(page.getByText('-R$ 22,00').first()).toBeVisible();

  await page.getByRole('checkbox', { name: 'Selecionar todos da lista' }).check();
  await bar.getByRole('button', { name: 'Marcar realizados' }).click();
  await expect(page.getByRole('region', { name: 'Resumo do mês' })).toContainText('132,00');
});

test('the dashboard adds the month up', async () => {
  await page.goto('/');
  const figures = page.getByRole('region', { name: 'Este mês' });
  await expect(figures).toContainText('132,00');
});

test('a read-only token reads through the API and cannot write', async ({ request, baseURL }) => {
  await page.goto('/settings');
  await page.getByRole('tab', { name: 'Tokens de API' }).click();
  await page.getByLabel('Para que serve').fill('Teste automatizado');
  await page.getByRole('button', { name: 'Gerar token' }).click();

  const secret = (await page.locator('.secret .value code').innerText()).trim();
  expect(secret).toMatch(/^fcf_/);
  const headers = { Authorization: `Bearer ${secret}` };

  const dashboard = await request.get(`${baseURL}/api/v1/dashboard`, { headers });
  expect(dashboard.status()).toBe(200);
  expect((await dashboard.json()).kpis.expense).toBe(132);

  const accounts = await (await request.get(`${baseURL}/api/v1/accounts`, { headers })).json();
  const write = await request.post(`${baseURL}/api/v1/entries`, {
    headers,
    data: { type: 'expense', text: 'Não devia entrar', value: 1, dueDate: '2026-01-01', accountId: accounts[0].id },
  });
  expect(write.status()).toBe(403);

  const people = await request.get(`${baseURL}/api/v1/workspace/members`, { headers });
  expect(people.status()).toBe(403);
});

test('the language changes without signing in again', async () => {
  await page.goto('/settings');
  await page.getByRole('button', { name: 'English (US)' }).click();

  await expect(page.getByRole('heading', { name: 'Settings' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Entries' }).first()).toBeVisible();

  await page.getByRole('button', { name: 'Português (Brasil)' }).click();
  await expect(page.getByRole('heading', { name: 'Configurações' })).toBeVisible();
});
