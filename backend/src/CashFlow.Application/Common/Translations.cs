namespace CashFlow.Application.Common;

/// <summary>
/// en-US catalog. The key is the pt-BR sentence exactly as written in the code; see <see cref="Loc"/>.
/// A unit test fails when a sentence used in the code has no entry here.
/// </summary>
internal static class Translations
{
   public static readonly Dictionary<string, string> EnUs = new()
   {
      // ---- general ----
      ["{0}: registro não encontrado."] = "{0}: record not found.",
      ["Há campos inválidos."] = "Some fields are invalid.",
      ["Preencha este campo."] = "This field is required.",
      ["O texto deve ter no máximo {0} caracteres."] = "The text must have at most {0} characters.",
      ["Informe um valor diferente de zero."] = "Enter a value other than zero.",
      ["Valor acima do limite suportado."] = "Value above the supported limit.",
      ["Data inválida."] = "Invalid date.",
      ["Informe um dia entre 1 e 31."] = "Enter a day between 1 and 31.",
      ["Período inválido."] = "Invalid period.",
      ["Período máximo de 50 anos."] = "The period is limited to 50 years.",
      ["Requisição inválida."] = "Invalid request.",
      ["Valor inválido. Use um destes: {0}."] = "Invalid value. Use one of: {0}.",
      ["Ocorreu um erro inesperado. Tente novamente."] = "Something went wrong. Please try again.",
      ["Você não tem permissão para esta operação."] = "You are not allowed to do this.",
      ["Autenticação necessária."] = "Authentication required.",
      ["Esta operação exige um usuário autenticado com senha; tokens de API não podem executá-la."] =
         "This operation requires a user signed in with a password; API tokens cannot perform it.",

      // ---- invoices and statements ----
      ["Esta conta não é um cartão de crédito."] = "This account is not a credit card.",
      ["Esta fatura não tem valor em aberto."] = "This invoice has nothing left to pay.",
      ["Para contar nesta fatura, o pagamento deve ficar entre {0} e {1}."] = "To count for this invoice, the payment must fall between {0} and {1}.",
      ["Envie o arquivo ou o texto do extrato."] = "Send the statement file or its text.",
      ["O extrato tem mais de {0} linhas; as demais foram ignoradas."] = "The statement has more than {0} lines; the rest were ignored.",
      ["O arquivo é grande demais (máximo de {0} MB)."] = "The file is too large (maximum of {0} MB).",
      ["Não foi possível ler este PDF. Copie o texto da fatura e cole aqui."] = "This PDF could not be read. Copy the text of the invoice and paste it here.",
      ["Envie ao menos uma linha do extrato."] = "Send at least one statement line.",
      ["Envie no máximo {0} linhas por vez."] = "Send at most {0} lines at a time.",
      ["Cada linha precisa de descrição e valor."] = "Every line needs a description and an amount.",
      ["Envie ao menos uma decisão."] = "Send at least one decision.",
      ["Envie no máximo {0} decisões por vez."] = "Send at most {0} decisions at a time.",
      ["Lançamento não encontrado."] = "Entry not found.",
      ["{0}: {1} criados, {2} conferidos, {3} atualizados"] = "{0}: {1} created, {2} confirmed, {3} updated",

      // ---- operations and undo ----
      ["O identificador da operação deve ter de 1 a 64 caracteres: letras, números, ponto, hífen ou sublinhado."] =
         "The operation id must have 1 to 64 characters: letters, digits, dot, hyphen or underscore.",
      ["A nota da operação deve ter no máximo {0} caracteres."] = "The operation note must have at most {0} characters.",
      ["Informe os registros ou a operação a desfazer."] = "Tell which records or which operation to undo.",
      ["Envie no máximo {0} registros por vez."] = "Send at most {0} records at a time.",
      ["Este tipo de registro não guarda o estado anterior."] = "This kind of record does not keep the previous state.",
      ["A outra ponta desta transferência não pôde ser desfeita."] = "The other leg of this transfer could not be undone.",
      ["Nenhum lançamento desta série foi restaurado."] = "No entry of this series was restored.",
      ["{0} alterações desfeitas, {1} conflitos"] = "{0} changes undone, {1} conflicts",
      ["O lançamento já existe novamente."] = "The entry already exists again.",
      ["O lançamento não existe mais."] = "The entry no longer exists.",
      ["O lançamento foi alterado depois desta operação."] = "The entry was changed after this operation.",
      ["A conta deste lançamento não existe mais."] = "The account of this entry no longer exists.",
      ["A categoria deste lançamento não existe mais."] = "The category of this entry no longer exists.",
      ["A série já existe novamente."] = "The series already exists again.",
      ["A série ainda tem lançamentos."] = "The series still has entries.",
      ["A série não existe mais."] = "The series no longer exists.",
      ["A série foi alterada depois desta operação."] = "The series was changed after this operation.",
      ["Já existe um orçamento para esta categoria."] = "This category already has a budget.",
      ["A categoria deste orçamento não existe mais."] = "The category of this budget no longer exists.",
      ["O orçamento não existe mais."] = "The budget no longer exists.",
      ["O orçamento foi alterado depois desta operação."] = "The budget was changed after this operation.",
      ["Série de lançamentos"] = "Series of entries",
      ["Registro de auditoria"] = "Audit record",

      // ---- nouns used by "not found" ----
      ["Conta"] = "Account",
      ["Categoria"] = "Category",
      ["Lançamento"] = "Entry",
      ["Transferência"] = "Transfer",
      ["Recorrência"] = "Recurrence",
      ["Espaço"] = "Workspace",
      ["Participante"] = "Member",
      ["Token"] = "Token",

      // ---- identity ----
      ["Informe um e-mail válido."] = "Enter a valid e-mail address.",
      ["A senha deve ter ao menos {0} caracteres."] = "The password must have at least {0} characters.",
      ["A senha deve ter no máximo {0} caracteres."] = "The password must have at most {0} characters.",
      ["O cadastro de novos usuários está desativado neste servidor."] = "Sign-up is disabled on this server.",
      ["Já existe uma conta com este e-mail."] = "There is already an account with this e-mail.",
      ["E-mail ou senha inválidos."] = "Invalid e-mail or password.",
      ["Muitas tentativas inválidas. Aguarde alguns minutos e tente novamente."] = "Too many failed attempts. Wait a few minutes and try again.",
      ["Sessão expirada. Entre novamente."] = "Session expired. Please sign in again.",
      ["Senha atual incorreta."] = "The current password is incorrect.",
      ["Você não participa mais deste espaço."] = "You are no longer a member of this workspace.",

      // ---- workspaces, members, tokens ----
      ["Minhas finanças"] = "My finances",
      ["Finanças de {0}"] = "{0}'s finances",
      ["Papel inválido."] = "Invalid role.",
      ["Não há conta com este e-mail. Peça para a pessoa se cadastrar primeiro."] = "No account uses this e-mail. Ask the person to sign up first.",
      ["Esta pessoa já participa do espaço."] = "This person is already a member of the workspace.",
      ["O espaço precisa de ao menos um proprietário."] = "The workspace needs at least one owner.",
      ["Seu papel neste espaço permite apenas tokens de leitura."] = "Your role in this workspace only allows read-only tokens.",
      ["Informe uma validade entre 1 e 3650 dias."] = "Enter a validity between 1 and 3650 days.",

      // ---- accounts ----
      ["Tipo de conta inválido."] = "Invalid account type.",
      ["Informe o dia de vencimento da fatura."] = "Enter the day the invoice is due.",
      ["Já existe uma conta com este nome."] = "There is already an account with this name.",
      ["Conta não encontrada."] = "Account not found.",
      ["Esta conta possui lançamentos. Desative-a para preservar o histórico."] = "This account has entries. Deactivate it instead, to keep the history.",
      ["Conta corrente"] = "Checking account",
      ["Carteira"] = "Wallet",

      // ---- categories ----
      ["Tipo inválido: use expense ou income."] = "Invalid type: use expense or income.",
      ["O nome não pode conter \" / \", que separa os níveis."] = "The name cannot contain \" / \", which separates the levels.",
      ["A categoria pai é de outro tipo."] = "The parent category is of another type.",
      ["Uma categoria não pode ficar dentro dela mesma ou de uma subcategoria sua."] = "A category cannot be placed inside itself or one of its subcategories.",
      ["O tipo de uma categoria não pode ser alterado."] = "The type of a category cannot be changed.",
      ["Categoria pai não encontrada."] = "Parent category not found.",
      ["Categoria não encontrada."] = "Category not found.",
      ["Já existe uma categoria com este nome neste nível."] = "There is already a category with this name at this level.",
      ["Esta categoria possui subcategorias. Remova ou mova as subcategorias primeiro."] = "This category has subcategories. Remove or move them first.",
      ["Esta categoria possui lançamentos. Use a edição em massa para movê-los antes de remover."] =
         "This category has entries. Use bulk editing to move them before removing it.",
      ["Sem categoria"] = "Uncategorized",
      ["{0} (direto)"] = "{0} (direct)",

      // ---- starter categories ----
      ["Salário"] = "Salary",
      ["Outras receitas"] = "Other income",
      ["Moradia"] = "Housing",
      ["Aluguel"] = "Rent",
      ["Energia"] = "Electricity",
      ["Água"] = "Water",
      ["Internet"] = "Internet",
      ["Alimentação"] = "Food",
      ["Mercado"] = "Groceries",
      ["Restaurantes"] = "Restaurants",
      ["Transporte"] = "Transport",
      ["Combustível"] = "Fuel",
      ["Transporte público"] = "Public transport",
      ["Saúde"] = "Health",
      ["Educação"] = "Education",
      ["Lazer"] = "Leisure",
      ["Outras despesas"] = "Other expenses",

      // ---- entries ----
      ["A categoria escolhida é de outro tipo (receita/despesa)."] = "The chosen category is of another type (income/expense).",
      ["Transferências não têm categoria nem descrição livre."] = "Transfers have no category or free description.",
      ["Transferências são sempre efetivadas."] = "Transfers are always settled.",
      ["Transferências são alteradas pela rota de transferências."] = "Transfers are changed through the transfers route.",
      ["O tipo de um lançamento não pode ser alterado."] = "The type of an entry cannot be changed.",
      ["Informe ao menos um lançamento."] = "Send at least one entry.",
      ["Envie no máximo {0} lançamentos por vez."] = "Send at most {0} entries at a time.",
      ["Lançamentos recorrentes precisam de uma categoria."] = "Recurring entries need a category.",
      ["Frequência inválida."] = "Invalid frequency.",
      ["A quantidade de repetições deve ser 0 (sem fim) ou entre 2 e {0}."] = "The number of occurrences must be 0 (open-ended) or between 2 and {0}.",
      ["Escolha contas diferentes para origem e destino."] = "Choose different accounts for origin and destination.",
      ["{0} lançamentos criados ({1} com as repetições)"] = "{0} entries created ({1} with the repetitions)",
      ["{0} lançamentos futuros removidos"] = "{0} future entries removed",

      // ---- bulk ----
      ["Selecione ao menos um lançamento."] = "Select at least one entry.",
      ["Selecione no máximo {0} lançamentos por vez."] = "Select at most {0} entries at a time.",
      ["Informe ao menos uma alteração."] = "Enter at least one change.",
      ["Escolha entre definir ou limpar a categoria."] = "Choose between setting and clearing the category.",
      ["Escolha entre substituir a descrição inteira ou um trecho."] = "Choose between replacing the whole description or an excerpt.",
      ["Escolha entre uma data fixa ou deslocar as datas."] = "Choose between a fixed date and shifting the dates.",
      ["O fator deve ser maior que zero."] = "The factor must be greater than zero.",
      ["Deslocamento acima do limite."] = "Shift above the limit.",
      ["{0} lançamentos alterados em massa"] = "{0} entries changed in bulk",
      ["{0} lançamentos excluídos em massa"] = "{0} entries deleted in bulk",
      ["{0} lançamentos não foram encontrados."] = "{0} entries were not found.",
      ["{0} lançamentos ignorados: a categoria escolhida é de outro tipo (receita/despesa)."] =
         "{0} entries skipped: the chosen category is of another type (income/expense).",
      ["{0} transferências ignoradas: em massa, transferências aceitam apenas mudança de data e de valor."] =
         "{0} transfers skipped: in bulk, transfers only accept date and value changes.",
      ["{0} transferências tiveram apenas data e valor alterados."] = "{0} transfers had only their date and value changed.",

      // ---- import ----
      ["O arquivo está vazio."] = "The file is empty.",
      ["O arquivo não tem lançamentos."] = "The file has no entries.",
      ["Colunas ausentes no arquivo: {0}."] = "Columns missing in the file: {0}.",
      ["O arquivo excede o limite de {0} linhas."] = "The file exceeds the limit of {0} rows.",
      ["Linha {0} ignorada: {1}"] = "Row {0} skipped: {1}",
      ["descrição vazia."] = "empty description.",
      ["data inválida."] = "invalid date.",
      ["valor inválido."] = "invalid value.",
      ["conta não informada."] = "missing account.",
      ["{0} lançamentos importados"] = "{0} entries imported",

      // ---- insights ----
      ["Contas em atraso"] = "Overdue bills",
      ["Há {0} lançamentos vencidos em aberto, somando {1}."] = "There are {0} overdue entries still open, adding up to {1}.",
      ["Saldo previsto negativo"] = "Negative projected balance",
      ["Se tudo o que está pendente for pago, o mês fecha em {0}."] = "If everything pending is settled, the month closes at {0}.",
      ["Despesas acima das receitas"] = "Expenses above income",
      ["Neste mês as despesas superam as receitas em {0}."] = "This month expenses exceed income by {0}.",
      ["Boa taxa de poupança"] = "Good savings rate",
      ["Você está guardando {0} da renda deste mês."] = "You are saving {0} of this month's income.",
      ["Orçamento estourado"] = "Over budget",
      ["{0} categorias já passaram do orçamento do mês."] = "{0} categories are already over this month's budget.",
      ["Gasto acima do habitual"] = "Spending above usual",
      ["{0}: {1} neste mês, {2} acima da média dos últimos 6 meses."] = "{0}: {1} this month, {2} above the average of the last 6 months.",
      ["Lançamentos sem categoria"] = "Uncategorized entries",
      ["{0} lançamentos do mês estão sem categoria; classifique-os para relatórios mais fiéis."] =
         "{0} entries of the month have no category; classify them for more accurate reports."
   };
}
