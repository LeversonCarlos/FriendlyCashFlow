import { expect, test, type Locator, type Page } from '@playwright/test';

/**
 * What a person does in the first days: opens an account, records what was spent and earned,
 * fixes several entries at once, pays a card invoice and checks it against the bank's statement,
 * reads the reports, hands a token to an agent and undoes what the agent did. All data is made up.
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

/** Types into a picker of accounts or categories and takes the first match. */
async function pick(scope: Locator, label: string, text: string) {
  await scope.getByRole('combobox', { name: label }).fill(text);
  await page.getByRole('option', { name: text }).first().click();
}

async function record(key: 'd' | 'r', description: string, value: string, account?: string) {
  // The keys belong to a loaded screen: right after a navigation there is nothing to hear them.
  await expect(page.locator('.screen-head h1')).toBeVisible();
  await page.keyboard.press(key);
  const form = page.getByRole('dialog');
  // The form puts the cursor in the description once it has opened. Typing starts after that,
  // as it does for a person: before, the cursor arriving would take the text of another field.
  await expect(form.getByRole('combobox', { name: 'Descrição' })).toBeFocused();
  await form.getByRole('combobox', { name: 'Descrição' }).fill(description);
  await form.getByLabel('Valor').fill(value);
  if (account) await pick(form, 'Conta', account);
  await form.getByRole('button', { name: 'Salvar', exact: true }).click();
  await expect(form).toBeHidden();
}

/** The window never scrolls: the bar and the footer of a screen stay put and only its list moves. */
async function expectFixedFrame() {
  const sizes = await page.evaluate(() => ({
    page: document.documentElement.scrollHeight,
    window: window.innerHeight,
    screen: document.querySelector('main > :not(router-outlet)')?.getBoundingClientRect().bottom,
  }));
  expect(sizes.page).toBeLessThanOrEqual(sizes.window);
  expect(sizes.screen).toBeLessThanOrEqual(sizes.window);
}

/**
 * The invoice of the test card (closes on the 20th) that a purchase made today falls on: the
 * one of this month, or the next once that one has closed. The screen opens on this month.
 */
function invoiceMonth(): string {
  const now = new Date();
  const month = new Date(now.getFullYear(), now.getMonth() + (now.getDate() > 20 ? 1 : 0), 1);
  return `${month.getFullYear()}-${String(month.getMonth() + 1).padStart(2, '0')}`;
}

/** The day that invoice is due (the 28th), as a person types it. */
function invoiceDue(): string {
  const [year, month] = invoiceMonth().split('-');
  return `28/${month}/${year}`;
}

const monthLabels = () =>
  page.locator('fcf-chart svg text').filter({ hasText: /^[a-zç]{3}( \d\d)?$/ });

test('a new person signs up and is invited to the first entry', async () => {
  await page.goto('/sign-up');
  await page.getByLabel('Nome').fill(person.name);
  await page.getByLabel('E-mail').fill(person.email);
  await page.getByLabel('Senha', { exact: true }).fill(person.password);
  await page.getByRole('button', { name: 'Criar conta' }).click();

  await expect(page.getByRole('heading', { name: 'Início' })).toBeVisible();
  await expect(page.getByText('Comece pelo primeiro lançamento')).toBeVisible();
});

test('expenses and income are recorded with one key each and land on the statement', async () => {
  await page.goto('/entries');
  await expect(page.getByText('Nada lançado neste período')).toBeVisible();

  await record('d', 'Mercado da semana', '100,00');
  await record('d', 'Padaria', '20,00');
  await record('r', 'Salário', '1.000,00');

  await expect(page.getByText('Mercado da semana')).toBeVisible();
  await expect(page.getByText('Lançamentos: 3')).toBeVisible();
  const summary = page.getByRole('group', { name: 'Resumo do mês' });
  await expect(summary).toContainText('1.000,00');
  await expect(summary).toContainText('120,00');
  await expectFixedFrame();
});

test('a line is paid in its own form, and its mark says so', async () => {
  const line = page.getByRole('row').filter({ hasText: 'Padaria' });
  await expect(line.getByLabel('Em aberto')).toBeVisible();

  await line.getByRole('cell', { name: 'Padaria' }).click();
  const form = page.getByRole('dialog');
  await form.getByLabel('Já paguei').check();
  await form.getByRole('button', { name: 'Salvar', exact: true }).click();

  await expect(line.getByLabel('Pago', { exact: true })).toBeVisible();
  await expect(page.getByText('2 em aberto')).toBeVisible();
});

test('the headings of the month filter its lines, as in a spreadsheet', async () => {
  await page.getByRole('button', { name: 'Descrições: Todas as descrições' }).click();
  const descriptions = page.getByRole('dialog', { name: 'Descrições' });
  await descriptions.getByText('Padaria', { exact: true }).click();
  await descriptions.getByText('Salário', { exact: true }).click();
  await descriptions.getByRole('button', { name: 'Pronto' }).click();

  await expect(page.getByText('2 de 3 lançamentos')).toBeVisible();
  await expect(page.getByText('Mercado da semana', { exact: true })).toBeHidden();
  // The figures of the month are still of the month, not of what is listed.
  await expect(page.getByRole('group', { name: 'Resumo do mês' })).toContainText('120,00');

  await page.getByRole('button', { name: 'Limpar filtros' }).click();
  await expect(page.getByText('Lançamentos: 3')).toBeVisible();
  await expect(page.getByText('Mercado da semana', { exact: true })).toBeVisible();
});

test('the statement follows the period: a far month, a walk, years and back', async () => {
  const now = new Date();
  const current = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
  const opener = page.locator('fcf-period-picker .bar-control');
  const panel = page.getByRole('dialog', { name: 'Período' });

  // Any two dates: a month of long ago is two typed days away.
  await opener.click();
  await panel.getByLabel('De').fill('01/03/2001');
  await panel.getByLabel('Até').fill('31/03/2001');
  await panel.getByRole('button', { name: 'Aplicar' }).click();
  await expect(page).toHaveURL(/m=2001-03/);

  // The arrows walk the same amount of time, and the panel stays open between two steps.
  await opener.click();
  await panel.getByRole('button', { name: 'Período anterior' }).click();
  await expect(page).toHaveURL(/m=2001-02/);
  await panel.getByRole('button', { name: 'Período seguinte' }).click();
  await expect(page).toHaveURL(/m=2001-03/);

  // The same panel offers the long periods on the screen that opens on a month.
  await panel.getByRole('button', { name: 'Últimos 10 anos' }).click();
  await expect(page).toHaveURL(/period=last10Years/);
  await expect(opener).toContainText('Últimos 10 anos');

  await opener.click();
  await panel.getByRole('button', { name: 'Mês atual' }).click();
  await expect(page).not.toHaveURL(/period=/);
  await expect(page).toHaveURL(new RegExp(`m=${current}`));
});

test('a transfer is one form and one line', async () => {
  await page.keyboard.press('t');
  const form = page.getByRole('dialog');
  await expect(form.getByRole('heading', { name: 'Nova transferência' })).toBeVisible();
  await pick(form, 'Sai de', 'Conta corrente');
  await pick(form, 'Entra em', 'Carteira');
  await form.getByLabel('Valor').fill('50,00');
  await form.getByRole('button', { name: 'Salvar', exact: true }).click();
  await expect(form).toBeHidden();

  // Both sides of the transfer are in the month, and the statement shows them as one line.
  await expect(page.locator('.route')).toHaveCount(1);
  await expect(page.locator('.route')).toContainText('Conta corrente');
  await expect(page.locator('.route')).toContainText('Carteira');
});

test('a search picks entries and changes them in one go', async () => {
  await page.goto('/search');
  await page.getByLabel('Descrição contém').fill('da');
  await expect(page.getByText('Encontrados: 2')).toBeVisible();
  await expectFixedFrame();

  // The head of a column filters like a spreadsheet: it lists what has a match, and how many.
  await page.getByRole('button', { name: /^Contas:/ }).click();
  const facet = page.getByRole('dialog', { name: 'Contas' });
  const counts = await facet.locator('.option .hint').allInnerTexts();
  expect(counts.map(Number).reduce((sum, count) => sum + count, 0)).toBe(2);
  await facet.locator('.option').first().click();
  await facet.getByRole('button', { name: 'Pronto' }).click();
  await expect(page.getByText(`Encontrados: ${counts[0]}`)).toBeVisible();
  await page.getByRole('button', { name: /^Contas:/ }).click();
  await facet.getByRole('button', { name: 'Todas as contas' }).click();
  await facet.getByRole('button', { name: 'Pronto' }).click();
  await expect(page.getByText('Encontrados: 2')).toBeVisible();

  // A click on the head of the values sorts by them, largest first.
  await page.getByRole('columnheader', { name: 'Valor' }).click();
  await expect(page.getByRole('columnheader', { name: 'Valor' })).toHaveAttribute(
    'aria-sort',
    'descending',
  );

  await page.getByRole('checkbox', { name: 'Selecionar todos da lista' }).check();
  await expect(page.getByText('Selecionados: 2')).toBeVisible();

  await page.getByRole('button', { name: 'Alterar' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('checkbox', { name: 'Valor' }).check();
  await dialog.getByLabel('Reajuste em %').fill('10');
  await dialog.getByRole('button', { name: 'Aplicar a 2 lançamentos' }).click();
  await expect(dialog).toBeHidden();

  await expect(page.getByText('-R$ 110,00')).toBeVisible();
  await expect(page.getByText('-R$ 22,00')).toBeVisible();
});

test('a card has an invoice, and paying it is said as paying it', async () => {
  await page.goto('/accounts');
  // Each kind of account has its own "Nova", and the form opens on that kind; it can be changed.
  await page.getByRole('button', { name: /^Nova conta/ }).first().click();
  const account = page.getByRole('dialog');
  await account.getByLabel('Nome da conta').fill('Cartão Teste');
  await account.getByRole('combobox', { name: 'Tipo' }).click();
  await page.getByRole('option', { name: 'Cartão de crédito' }).click();
  // A card is the one account with a calendar of its own: without the due day there is no invoice.
  await account.getByLabel('Dia do fechamento').fill('20');
  await account.getByLabel('Dia do vencimento').fill('28');
  await account.getByRole('button', { name: 'Salvar', exact: true }).click();
  await expect(account).toBeHidden();

  await page.goto('/entries');
  await record('d', 'Livraria', '80,00', 'Cartão Teste');

  await page.goto(`/cards?m=${invoiceMonth()}`);
  const invoice = page.getByRole('region', { name: 'Resumo da fatura' });
  await expect(invoice).toContainText('80,00');
  await expect(page.getByText('Livraria')).toBeVisible();
  await expectFixedFrame();

  await page.getByRole('button', { name: 'Pagar fatura' }).click();
  const payment = page.getByRole('dialog');
  await pick(payment, 'Pagar com', 'Conta corrente');
  // A payment counts for the invoice it is made in the days of: the day it is due is one of them.
  await payment.getByLabel('Data').fill(invoiceDue());
  await payment.getByRole('button', { name: 'Pagar fatura', exact: true }).click();
  await expect(payment).toBeHidden();
  await expect(page.getByText('Pago com Conta corrente')).toBeVisible();

  // On the statement the payment reads as what it was, not as a transfer between accounts.
  await page.goto(`/entries?m=${invoiceMonth()}`);
  await expect(page.getByRole('cell', { name: 'Pagamento de fatura', exact: true })).toBeVisible();
});

test('the bank statement of a card is read, reviewed, recorded and undone as one round', async () => {
  const today = new Date();
  const day = `${String(today.getDate()).padStart(2, '0')}/${String(today.getMonth() + 1).padStart(2, '0')}/${today.getFullYear()}`;

  await page.goto(`/cards?m=${invoiceMonth()}`);
  await page.getByRole('button', { name: 'Conferir fatura' }).click();
  const check = page.getByRole('dialog');

  // The invoice of another month is said to be before anything is compared.
  await check
    .getByRole('textbox', { name: 'Ou cole aqui o texto da fatura' })
    .fill('Vencimento 28/03/2025\n02/03 LIVRARIA 80,00');
  await check.getByRole('button', { name: 'Ler fatura' }).click();
  await expect(check.getByText('Esta fatura parece ser de março de 2025')).toBeVisible();
  await check.getByRole('button', { name: 'Conferir essa' }).click();
  await expect(check.getByRole('heading', { name: /fatura de março de 2025/ })).toBeVisible();
  await check.getByRole('button', { name: 'Cancelar' }).click();
  await expect(check).toBeHidden();

  await page.getByRole('button', { name: 'Conferir fatura' }).click();
  await check
    .getByRole('textbox', { name: 'Ou cole aqui o texto da fatura' })
    .fill(`${day} LIVRARIA 80,00\n${day} POSTO DA ESQUINA 150,00`);
  await check.getByRole('button', { name: 'Ler fatura' }).click();

  // One line is the purchase already recorded, still open; the other is new. Nothing is written yet.
  const part = (name: string) => check.getByRole('rowheader', { name });
  await expect(part('Modificados 1')).toBeVisible();
  await expect(part('Novos 1')).toBeVisible();

  // The same place on the statement can be two things: the amount and the day tell which.
  await check.getByRole('button', { name: 'Editar POSTO DA ESQUINA' }).click();
  const line = page.getByRole('dialog').last();
  await line.getByRole('combobox', { name: 'Descrição' }).first().fill('Combustível');
  await line.getByRole('button', { name: 'Adicionar regra' }).click();
  await line.getByRole('button', { name: 'Adicionar regra' }).click();
  const rules = line.getByRole('group');
  await line.getByRole('button', { name: 'Salvar' }).click();
  await expect(line.getByRole('alert')).toContainText('valem para o mesmo dia e valor');
  await rules.nth(0).getByRole('textbox', { name: 'até' }).fill('60,00');
  await rules.nth(0).getByRole('combobox', { name: 'Descrição' }).fill('Lanche');
  await rules.nth(1).getByRole('textbox', { name: 'Valor de' }).fill('60,01');
  await line.getByRole('button', { name: 'Salvar' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(1);
  await expect(check.getByText('Combustível')).toBeVisible();

  await check.getByRole('button', { name: 'Gravar 2 alterações' }).click();
  await expect(check.getByText('Fatura conferida')).toBeVisible();
  await expect(check.getByText('Criados: 1')).toBeVisible();
  await expect(check.getByText('Confirmados: 1')).toBeVisible();

  await check.getByRole('button', { name: 'Desfazer tudo' }).click();
  // The link lands on the records of that round alone; ticking them all undoes the round.
  await expect(page).toHaveURL(/section=audit&operation=/);
  await page.getByRole('checkbox', { name: 'Marcar todos os que dá para desfazer' }).check();
  await page.getByRole('button', { name: 'Desfazer marcados' }).click();
  const undo = page.getByRole('dialog');
  await expect(undo.getByText('Serão desfeitas')).toBeVisible();
  await undo.getByRole('button', { name: /^Desfazer \d+ alteraç/ }).click();
  await expect(undo).toBeHidden();

  await page.goto(`/cards?m=${invoiceMonth()}`);
  await expect(page.getByText('Livraria')).toBeVisible();
  await expect(page.getByText('Combustível')).toBeHidden();
});

test('a report follows the period, ready-made or any two dates', async () => {
  await page.goto('/reports');
  await expect(monthLabels()).toHaveCount(12);

  await page.getByRole('button', { name: 'Período' }).click();
  await page.getByRole('button', { name: 'Últimos 6 meses' }).click();
  await expect(monthLabels()).toHaveCount(6);

  const year = new Date().getFullYear();
  await page.getByRole('button', { name: 'Período' }).click();
  const range = page.getByRole('dialog', { name: 'Período' });
  await range.getByLabel('De').fill(`01/01/${year}`);
  await range.getByLabel('Até').fill(`31/03/${year}`);
  await range.getByRole('button', { name: 'Aplicar' }).click();
  await expect(monthLabels()).toHaveCount(3);
  await expectFixedFrame();
});

test('every report answers without an error', async () => {
  for (const tab of ['Categorias', 'Orçamento', 'Patrimônio', 'Compromissos', 'Fluxo de caixa']) {
    await page.getByRole('tab', { name: tab }).click();
    // A report is there once nothing in it is still loading; a new account may have no table to show.
    await expect(page.getByRole('tab', { name: tab })).toHaveAttribute('aria-selected', 'true');
    await expect(page.locator('.report')).toBeVisible();
    await expect(page.locator('.report mat-progress-bar')).toHaveCount(0);
    await expect(page.locator('.report [role="alert"]')).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Tentar de novo' })).toBeHidden();
  }
});

test('what an agent does with a token is one round in the audit trail, and can be undone', async ({
  request,
  baseURL,
}) => {
  await page.goto('/settings?section=tokens');
  await page.getByLabel('Para que serve').fill('Agente de teste');
  await page.getByRole('combobox', { name: 'Permissão' }).click();
  await page.getByRole('option', { name: 'Leitura e escrita' }).click();
  await page.getByRole('button', { name: 'Gerar token' }).click();

  const secret = (await page.locator('.secret .value code').innerText()).trim();
  expect(secret).toMatch(/^fcf_/);
  const round = `agente-${Date.now()}`;
  const headers = {
    Authorization: `Bearer ${secret}`,
    'X-Operation-Id': round,
    'X-Operation-Note': 'Rodada de teste do agente',
  };
  const api = `${baseURL}/api/v1`;

  const accounts = await (await request.get(`${api}/accounts`, { headers })).json();
  const today = new Date().toISOString().slice(0, 10);
  for (const text of ['Lançado pelo agente 1', 'Lançado pelo agente 2']) {
    const created = await request.post(`${api}/entries`, {
      headers,
      data: {
        type: 'expense',
        text,
        value: 10,
        dueDate: today,
        accountId: accounts[0].id,
      },
    });
    expect(created.status()).toBeLessThan(300);
    expect(created.headers()['x-operation-id']).toBe(round);
  }

  // A token never manages people, and never undoes: that stays with the person.
  expect((await request.get(`${api}/workspace/members`, { headers })).status()).toBe(403);
  const undoByToken = await request.post(`${api}/workspace/audit/undo`, {
    headers,
    data: { operationId: round },
  });
  expect(undoByToken.status()).toBe(403);

  await page.goto('/settings?section=audit');
  const line = page.locator('.round').filter({ hasText: 'Rodada de teste do agente' });
  await expect(line).toContainText('Agente de teste');
  await expect(line).toContainText('token');
  await expect(line).toContainText('2 lançamentos criados');
  await line.getByRole('button', { name: 'Desfazer' }).click();
  const undo = page.getByRole('dialog');
  await expect(undo.getByText('Desfazer a rodada')).toBeVisible();
  await undo.getByRole('button', { name: 'Desfazer 2 alterações' }).click();
  await expect(undo).toBeHidden();

  await page.goto('/search');
  await page.getByLabel('Descrição contém').fill('Lançado pelo agente');
  await expect(page.getByText('Nenhum lançamento com esses filtros')).toBeVisible();
});

test('a bill that repeats can be given an end, and the home screen looks thirty days ahead', async () => {
  await page.goto('/entries');
  await expect(page.locator('.screen-head h1')).toBeVisible();
  await page.keyboard.press('d');
  const form = page.getByRole('dialog');
  await expect(form.getByRole('combobox', { name: 'Descrição' })).toBeFocused();
  await form.getByRole('combobox', { name: 'Descrição' }).fill('Internet de casa');
  await form.getByLabel('Valor').fill('99,90');
  await pick(form, 'Categoria', 'Internet');
  await form.getByLabel('Repete ou é parcelado').check();
  await form.getByLabel('Sem data para acabar').check();
  await form.getByRole('button', { name: 'Salvar', exact: true }).click();
  await expect(form).toBeHidden();

  await page.goto('/recurrences');
  const series = page.getByRole('listitem').filter({ hasText: 'Internet de casa' });
  await series.getByRole('button', { name: 'Internet de casa' }).click();
  const review = page.getByRole('dialog');
  await review.getByRole('radio', { name: 'Termina depois de um número de lançamentos' }).check();
  await review.getByLabel('Total de lançamentos').fill('6');
  await review.getByRole('button', { name: 'Salvar' }).click();
  await expect(page.getByText('Série atualizada')).toBeVisible();
  await expect(series).toContainText('/6');

  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'A pagar e a receber' })).toBeVisible();
  await expect(page.getByText('A vencer em 30 dias')).toBeVisible();
  await expect(page.getByText('Saldo do dia')).toBeVisible();
});

test('the language model is set in steps, and nothing is asked of a provider before a key is given', async () => {
  await page.goto('/settings?section=assistant');
  await expect(page.getByRole('heading', { name: 'Nenhum modelo configurado' })).toBeVisible();
  await page.getByRole('button', { name: 'Configurar' }).click();

  const providers = page.getByRole('radiogroup', { name: 'Escolha o provedor' });
  await expect(providers.getByRole('radio')).toHaveCount(4);
  await providers.getByRole('radio', { name: /DeepSeek/ }).check();
  await page.getByRole('button', { name: 'Continuar' }).click();

  await expect(page.getByRole('link', { name: 'platform.deepseek.com' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Conferir a chave' })).toBeDisabled();
  await page.getByRole('button', { name: 'Voltar' }).click();
  await page.getByRole('button', { name: 'Cancelar' }).click();
  await expect(page.getByRole('heading', { name: 'Nenhum modelo configurado' })).toBeVisible();
});

test('the workspace is kept in one currency, and its owner changes it', async () => {
  await page.goto('/settings');
  await page.getByRole('tab', { name: 'Espaço e pessoas' }).click();
  const currency = page.getByRole('combobox', { name: 'Moeda' });
  await expect(currency).toContainText('BRL');

  await currency.click();
  await page.getByRole('option', { name: 'USD' }).click();
  await expect(page.getByText('Moeda alterada')).toBeVisible();
  await expect(currency).toContainText('USD');
  // Nothing is converted: the same amounts are now read in the other currency, on every screen.
  await page.goto('/');
  await expect(page.getByText(/US\$\s/).first()).toBeVisible();
  await expect(page.getByText(/(?<!US)R\$\s/)).toHaveCount(0);

  await page.goto('/settings');
  await page.getByRole('tab', { name: 'Espaço e pessoas' }).click();
  await page.getByRole('combobox', { name: 'Moeda' }).click();
  await page.getByRole('option', { name: 'BRL' }).click();
  await expect(page.getByText('Moeda alterada')).toBeVisible();
  await expect(page.getByRole('combobox', { name: 'Moeda' })).toContainText('BRL');
  await page.goto('/');
  await expect(page.getByText(/(?<!US)R\$\s/).first()).toBeVisible();
});

test('the language is the one of the browser', async ({ browser }) => {
  const english = await browser.newContext({ locale: 'en-US' });
  const tab = await english.newPage();
  await tab.goto('/sign-in');
  await expect(tab.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible();
  await english.close();
});
