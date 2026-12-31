using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Accounts;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Auditing;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Identity;
using CashFlow.Application.Invoices;
using CashFlow.Application.Statements;
using CashFlow.Application.Workspaces;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CashFlow.IntegrationTests;

/// <summary>Credit card invoices and the reconciliation of a statement. Every statement here is made up.</summary>
[Collection(ApiCollection.Name)]
public class InvoiceAndStatementTests(ApiFactory api)
{
   private static readonly DateOnly Due = new(2026, 3, 10);

   private static Task<AccountDto> Card(ApiSession session, string name = "Cartão", short? closingDay = null) =>
      session.Post<AccountDto>("accounts", new AccountInput(name, AccountType.CreditCard, ClosingDay: closingDay, DueDay: 10));

   // ---- invoices ------------------------------------------------------------------------------

   [Fact]
   public async Task A_card_pays_the_invoice_of_another_card_and_that_is_charged_on_its_own_invoice()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var main = await Card(ana, "Principal");
      var streaming = await Card(ana, "Assinaturas");
      await ana.Expense(main.Id, 1000m, Due, "Mercado", paid: true);
      await ana.Expense(streaming.Id, 650m, Due, "Filmes", paid: true);

      var settled = await ana.Post<InvoiceDto>($"accounts/{streaming.Id}/invoices/2026/3/pay", new PayInvoiceRequest(main.Id, Date: Due));
      Assert.Equal((650m, 650m, 0m, "paid"), (settled.Total, settled.Paid, settled.Open, settled.Status));
      Assert.Equal("Principal", settled.Payments!.Single().FromAccountText);

      // The main card owes what it bought and what it paid for the other card, and says so line by line.
      var owed = await ana.Get<InvoiceDto>($"accounts/{main.Id}/invoices/2026/3");
      Assert.Equal((1650m, 0m, 1650m, 2, "open"), (owed.Total, owed.Paid, owed.Open, owed.EntryCount, owed.Status));
      Assert.Equal(["Mercado", "Transferência para Assinaturas"], owed.Entries!.Select(x => x.Text));
      Assert.Empty(owed.Payments!);
      var listed = (await ana.Get<List<InvoiceDto>>($"accounts/{main.Id}/invoices?year=2026")).Single();
      Assert.Equal((1650m, 0m, 1650m, 2), (listed.Total, listed.Paid, listed.Open, listed.EntryCount));

      // Paid at last from a real account, in one payment.
      var paid = await ana.Post<InvoiceDto>($"accounts/{main.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id, Date: Due));
      Assert.Equal((1650m, 1650m, 0m, "paid"), (paid.Total, paid.Paid, paid.Open, paid.Status));
      Assert.Equal((Due, 1650m, "Corrente"), paid.Payments!.Select(x => (x.Date, x.Value, x.FromAccountText)).Single());
   }

   [Fact]
   public async Task An_invoice_is_what_is_due_on_the_card_in_the_month_and_is_paid_from_another_account()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var card = await Card(ana);
      await ana.Expense(card.Id, 100m, Due, "Padaria");
      await ana.Expense(card.Id, 250m, Due, "Loja", paid: true);
      await ana.Income(card.Id, 50m, Due.AddDays(-2), "Estorno da loja");
      await ana.Expense(card.Id, 999m, Due.AddMonths(1), "Mês que vem");

      var invoice = await ana.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/3");

      Assert.Equal((300m, 0m, 300m, 3, 2, "open", true), (invoice.Total, invoice.Paid, invoice.Open, invoice.EntryCount, invoice.PendingCount, invoice.Status, invoice.Overdue));
      // No closing day on the account: assumed ten days before the due date.
      Assert.Equal((new DateOnly(2026, 2, 28), true, Due), (invoice.ClosingDate, invoice.ClosingEstimated, invoice.DueDate));
      Assert.Equal(["Estorno da loja", "Padaria", "Loja"], invoice.Entries!.Select(x => x.Text));
      Assert.Empty(invoice.Payments!);

      // Part of it first; the rest by default.
      var partial = await ana.Post<InvoiceDto>($"accounts/{card.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id, 100m, new DateOnly(2026, 3, 5)));
      Assert.Equal((100m, 200m, "partial"), (partial.Paid, partial.Open, partial.Status));

      var paid = await ana.Post<InvoiceDto>($"accounts/{card.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id));
      Assert.Equal((300m, 0m, "paid", false), (paid.Paid, paid.Open, paid.Status, paid.Overdue));
      // Today is outside the cycle of an old invoice, so the payment is dated on its due date.
      Assert.Equal([(new DateOnly(2026, 3, 5), 100m, "Corrente"), (Due, 200m, "Corrente")], paid.Payments!.Select(x => (x.Date, x.Value, x.FromAccountText)));
      Assert.Equal(checking.Id, paid.Payments![0].FromAccountId);

      // It is a transfer like any other: it shows in the ledger of both accounts and in the audit trail.
      var march = await ana.Month(Due, checking.Id);
      Assert.Equal(2, march.Entries.Count(x => x.TransferId is not null));
      var audit = await ana.Get<Paged<AuditDto>>("workspace/audit?entity=invoice");
      Assert.Equal(2, audit.Total);
      Assert.All(audit.Items, x => Assert.Equal(2, x.Changes));

      var year = await ana.Get<List<InvoiceDto>>($"accounts/{card.Id}/invoices?year=2026");
      Assert.Equal([(3, 300m, 300m, "paid"), (4, 999m, 0m, "open")], year.Select(x => (x.Month, x.Total, x.Paid, x.Status)));
      Assert.All(year, x => Assert.Null(x.Entries));
   }

   [Fact]
   public async Task The_closing_day_of_the_card_defines_the_cycle_of_its_invoices()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var card = await Card(ana, closingDay: 3);
      var late = await Card(ana, "Cartão que fecha no fim do mês", closingDay: 28);
      await ana.Expense(card.Id, 80m, Due, "Farmácia");
      await ana.Expense(late.Id, 40m, Due, "Livro");

      var invoice = await ana.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/3");
      Assert.Equal((new DateOnly(2026, 3, 3), false), (invoice.ClosingDate, invoice.ClosingEstimated));
      // A closing day after the due day is the one of the month before.
      Assert.Equal(new DateOnly(2026, 2, 28), (await ana.Get<InvoiceDto>($"accounts/{late.Id}/invoices/2026/3")).ClosingDate);

      // A payment counts for the invoice that was open when it was made: after it closed, until the next one closes.
      var early = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, $"accounts/{card.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id, Date: new DateOnly(2026, 3, 3)));
      Assert.Contains("date", early.Errors!.Keys);
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, $"accounts/{card.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id, Date: new DateOnly(2026, 4, 4)));

      var paid = await ana.Post<InvoiceDto>($"accounts/{card.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id, Date: new DateOnly(2026, 4, 3)));
      Assert.Equal("paid", paid.Status);
      Assert.Equal("empty", (await ana.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/4")).Status);
   }

   [Fact]
   public async Task Invoices_exist_only_for_credit_cards_of_the_workspace()
   {
      var ana = await api.RegisterAsync();
      var bia = await api.RegisterAsync("Bia");
      var checking = await ana.Account("Corrente");
      var card = await Card(ana);

      var notACard = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, $"accounts/{checking.Id}/invoices");
      Assert.Contains("accountId", notACard.Errors!.Keys);
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, $"accounts/{card.Id}/invoices/2026/13");
      var nothing = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, $"accounts/{card.Id}/invoices/2026/3/pay", new PayInvoiceRequest(checking.Id));
      Assert.Contains("amount", nothing.Errors!.Keys);

      await bia.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"accounts/{card.Id}/invoices");
      await bia.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"accounts/{card.Id}/invoices/2026/3");
   }

   // ---- statements ----------------------------------------------------------------------------

   private const string Statement = """
      FATURA CARTAO EXEMPLO - VENCIMENTO 10/05/2026
      03/04 PADARIA ESTRELA 0123 SAO PAULO 23,90
      05/04 CONTA DE CELULAR 89,90
      07/04 LIVRARIA EXEMPLO PARCELA 02/05 60,00
      09/04 PAGAMENTO EFETUADO 500,00-
      TOTAL DA FATURA 173,80
      """;

   [Fact]
   public async Task A_statement_is_read_compared_with_the_invoice_and_applied_as_one_round_that_can_be_undone()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      var books = await ana.Category("Livros e revistas");
      var due = new DateOnly(2026, 5, 10);
      var bakery = await ana.Expense(card.Id, 23.90m, due, "Padaria Estrela");
      var phone = await ana.Expense(card.Id, 80m, due, "Conta de celular");
      var gym = await ana.Expense(card.Id, 99m, due, "Academia");

      // 1. Read.
      var parsed = await ana.Post<ParsedStatement>("statements/parse", new ParseStatementRequest(Statement, 2026, 5));
      Assert.Equal(("text", 4, 173.80m, 2), (parsed.Format, parsed.Lines.Count, parsed.Total, parsed.Skipped));

      // 2. Compare: nothing is written.
      var reconciliation = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, parsed.Lines));
      Assert.Equal(due, reconciliation.DueDate);
      Assert.Equal(["matched", "matched", "new", "ignored"], reconciliation.Lines.Select(x => x.Status));
      Assert.Equal(new ReconciliationSummaryDto(4, 2, 1, 0, 1, 173.80m, 202.90m, -29.10m), reconciliation.Summary);
      Assert.Equal([gym.Id], reconciliation.Missing.Select(x => x.Id));

      var (same, revalued, fresh, payment) = (reconciliation.Lines[0], reconciliation.Lines[1], reconciliation.Lines[2], reconciliation.Lines[3]);
      Assert.Equal((bakery.Id, "settle", true), (same.Entry!.Id, same.Decision.Action, same.Changes!.MarkPaid));
      Assert.Equal((phone.Id, "update", (decimal?)89.90m), (revalued.Entry!.Id, revalued.Decision.Action, revalued.Changes!.Value));
      Assert.Equal(("create", "LIVRARIA EXEMPLO", 60m, due, "none"), (fresh.Decision.Action, fresh.Proposal!.Text, fresh.Proposal.Value, fresh.Proposal.DueDate, fresh.Proposal.Source));
      Assert.Equal(new StatementInstallment(2, 5), fresh.Line.Installment);
      Assert.Equal(("payment", "ignore"), (payment.Reason, payment.Decision.Action));
      Assert.False((await ana.Get<EntryDto>($"entries/{bakery.Id}")).Paid);

      // 3. Apply what was suggested, with the new entry given a proper name and category.
      var decisions = reconciliation.Lines.Select(x => x.Decision).ToList();
      decisions[2] = decisions[2] with { Text = "Livraria", CategoryId = books.Id };
      var applied = await ana.Post<StatementApplyResult>("statements/apply", new ApplyStatementRequest(card.Id, 2026, 5, decisions));

      Assert.Equal((1, 1, 1, 1), (applied.Created, applied.Settled, applied.Updated, applied.Ignored));
      Assert.Equal((272.80m, 4, 1), (applied.Invoice!.Total, applied.Invoice.EntryCount, applied.Invoice.PendingCount));
      var created = applied.Invoice.Entries!.Single(x => x.Text == "Livraria");
      Assert.Equal((60m, due, true, (long?)books.Id), (created.Value, created.DueDate, created.Paid, created.CategoryId));
      Assert.Equal((89.90m, true), ((await ana.Get<EntryDto>($"entries/{phone.Id}")).Value, (await ana.Get<EntryDto>($"entries/{phone.Id}")).Paid));

      // The same statement again has nothing left to do.
      var again = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, parsed.Lines));
      Assert.Equal(["ignore", "ignore", "ignore", "ignore"], again.Lines.Select(x => x.Decision.Action));
      Assert.Equal(0m, again.Summary.Difference + 99m);

      // 4. Next month the description is recognised: the workspace learned how it calls it.
      var june = await ana.Post<ReconciliationDto>("statements/reconcile",
         new ReconcileStatementRequest(card.Id, 2026, 6, [new StatementLine(new DateOnly(2026, 5, 7), "LIVRARIA EXEMPLO", 60m, "purchase", new StatementInstallment(3, 5))]));
      Assert.Equal(("alias", "Livraria", (long?)books.Id, "Livros e revistas", 1m),
         (june.Lines[0].Proposal!.Source, june.Lines[0].Proposal!.Text, june.Lines[0].Proposal!.CategoryId, june.Lines[0].Proposal!.CategoryText, june.Lines[0].Proposal!.Confidence));

      // 5. The whole round is one audit record and comes back with one undo.
      var audit = await ana.Get<Paged<AuditDto>>($"workspace/audit?operationId={applied.OperationId}");
      var record = Assert.Single(audit.Items);
      Assert.Equal(("statement.apply", 3, true), (record.Action, record.Changes, record.Undoable));

      var undone = await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest(null, applied.OperationId, false));
      Assert.Equal((3, 0), (undone.Undone, undone.Conflicts));
      var invoice = await ana.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/5");
      Assert.Equal((202.90m, 3, 3), (invoice.Total, invoice.EntryCount, invoice.PendingCount));
   }

   [Fact]
   public async Task The_patterns_of_the_workspace_suggest_the_description_and_category_of_a_new_line()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      var food = await ana.Category("Comida de casa");
      var market = await ana.Category("Feira e mercado", parentId: food.Id);
      await ana.Expense(card.Id, 150m, new DateOnly(2026, 1, 10), "Mercado Bom Preço", market.Id, paid: true);

      var reconciliation = await ana.Post<ReconciliationDto>("statements/reconcile",
         new ReconcileStatementRequest(card.Id, 2026, 5, [new StatementLine(new DateOnly(2026, 4, 20), "MERCADO BOM PRECO LJ 12", 210.35m, "purchase")]));

      var proposal = reconciliation.Lines[0].Proposal!;
      Assert.Equal(("pattern", "Mercado Bom Preço", (long?)market.Id, "Comida de casa / Feira e mercado"), (proposal.Source, proposal.Text, proposal.CategoryId, proposal.CategoryText));
      Assert.True(proposal.Confidence >= 0.5m);
      Assert.Equal((market.Id, "Mercado Bom Preço"), (reconciliation.Lines[0].Decision.CategoryId, reconciliation.Lines[0].Decision.Text));
   }

   [Fact]
   public async Task Lines_that_cannot_be_told_apart_are_left_to_the_person_and_a_choice_teaches_a_better_description()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      var gifts = await ana.Category("Presentes de aniversário");
      var due = new DateOnly(2026, 5, 10);
      var first = await ana.Expense(card.Id, 42m, due, "Presente da Bia");
      var second = await ana.Expense(card.Id, 42m, due, "Farmácia");
      StatementLine[] lines = [new(new DateOnly(2026, 4, 2), "EC *XPTO 9981", 42m, "purchase")];

      var reconciliation = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, lines));
      var line = Assert.Single(reconciliation.Lines);
      Assert.Equal(("ambiguous", "ignore"), (line.Status, line.Decision.Action));
      Assert.Equal([first.Id, second.Id], line.Candidates!.Select(x => x.Entry.Id).Order());
      Assert.Empty(reconciliation.Missing);

      // The person says which one it is, and gives it a category.
      var applied = await ana.Post<StatementApplyResult>("statements/apply", new ApplyStatementRequest(card.Id, 2026, 5,
         [new StatementDecision("update", first.Id, "EC *XPTO 9981", CategoryId: gifts.Id)]));
      Assert.Equal(1, applied.Updated);
      var entry = await ana.Get<EntryDto>($"entries/{first.Id}");
      Assert.Equal(("Presente da Bia", true, (long?)gifts.Id), (entry.Text, entry.Paid, entry.CategoryId));

      // From then on that description means that entry.
      var next = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, lines));
      Assert.Equal(("matched", first.Id, (decimal?)1m), (next.Lines[0].Status, next.Lines[0].Entry!.Id, next.Lines[0].Similarity));
      Assert.Equal([second.Id], next.Missing.Select(x => x.Id));
   }

   [Fact]
   public async Task The_same_description_means_different_things_by_amount_and_day_and_each_round_teaches_it()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      var bread = await ana.Category("Pães");
      var market = await ana.Category("Compra do mês");
      StatementLine Shop(int month, int day, decimal amount) => new(new DateOnly(2026, month, day), "DOCEIRA MODELO 0123", amount, "purchase");
      Task<ReconciliationDto> Reconcile(int month, params StatementLine[] lines) =>
         ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, month, lines));
      Task<StatementApplyResult> Apply(int month, params StatementDecision[] decisions) =>
         ana.Post<StatementApplyResult>("statements/apply", new ApplyStatementRequest(card.Id, 2026, month, decisions));

      // The first time nobody knows what it is; the person says it, one thing for each amount.
      var april = await Reconcile(5, Shop(4, 6, 12.50m), Shop(4, 10, 186m));
      Assert.All(april.Lines, x => Assert.Equal("none", x.Proposal!.Source));
      await Apply(5,
         april.Lines[0].Decision with { Text = "Pãezinhos", CategoryId = bread.Id },
         april.Lines[1].Decision with { Text = "Despesas do mês", CategoryId = market.Id });

      // From then on the amount says which one it is.
      var may = await Reconcile(6, Shop(5, 7, 20m), Shop(5, 8, 240m));
      Assert.Equal([("alias", "Pãezinhos", (long?)bread.Id), ("alias", "Despesas do mês", market.Id)],
         may.Lines.Select(x => (x.Proposal!.Source, x.Proposal.Text, x.Proposal.CategoryId)));
      var learned = await ana.Get<List<StatementRuleDto>>("statements/rules?text=DOCEIRA%20MODELO");
      Assert.Equal([(null, (decimal?)99m, "Pãezinhos", "Pães"), (99.01m, null, "Despesas do mês", "Compra do mês")],
         learned.Select(x => (x.MinValue, x.MaxValue, x.Text, x.CategoryText)));
      Assert.Equal([0, 1, 2, 3, 4, 5, 6], learned[0].Days);

      // The person writes it their way, and that is what counts from there on.
      var written = await ana.Put<List<StatementRuleDto>>("statements/rules", new StatementRulesRequest("DOCEIRA MODELO 0123",
      [
         new(null, 55.27m, [1, 2, 3, 4, 5], "Pãezinhos", bread.Id),
         new(null, 55.27m, [0, 6], "Lanche", null),
         new(55.28m, null, [0, 1, 2, 3, 4, 5, 6], "Despesas do mês", market.Id)
      ]));
      Assert.Equal(["Pãezinhos", "Lanche", "Despesas do mês"], written.Select(x => x.Text));
      var again = await Reconcile(6, Shop(5, 7, 20m), Shop(5, 9, 20m), Shop(5, 8, 60m));
      Assert.Equal([("rule", "Pãezinhos"), ("rule", "Lanche"), ("rule", "Despesas do mês")], again.Lines.Select(x => (x.Proposal!.Source, x.Proposal.Text)));

      // An entry still open with another name gets the one of the rule; a settled one keeps the name it was given.
      var due = new DateOnly(2026, 7, 10);
      await ana.Expense(card.Id, 30m, due, "Doceira");
      await ana.Expense(card.Id, 90m, due, "Pãezinhos", paid: true);
      await ana.Expense(card.Id, 31m, due, "Pãezinhos da festa");
      var july = await Reconcile(7, Shop(6, 3, 30m), Shop(6, 4, 90m), Shop(6, 5, 31m));
      Assert.All(july.Lines, x => Assert.Equal("matched", x.Status));
      Assert.Equal(["Pãezinhos", null, null], july.Lines.Select(x => x.Changes!.Text));
      Assert.Equal((long?)bread.Id, july.Lines[0].Changes!.CategoryId);

      // Without rules, the description is forgotten.
      Assert.Empty(await ana.Put<List<StatementRuleDto>>("statements/rules", new StatementRulesRequest("DOCEIRA MODELO", [])));
      Assert.Equal("none", (await Reconcile(8, Shop(7, 7, 20m))).Lines[0].Proposal!.Source);
   }

   [Fact]
   public async Task Rules_that_answer_twice_for_the_same_amount_and_day_are_refused_naming_both()
   {
      var ana = await api.RegisterAsync();
      var bia = await api.RegisterAsync("Bia");
      var salary = await ana.Category("Rendas da casa", EntryType.Income);
      int[] week = [0, 1, 2, 3, 4, 5, 6];
      Task<Problem> Refused(params StatementRuleDto[] rules) =>
         ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Put, "statements/rules", new StatementRulesRequest("LOJA MODELO", rules));

      var twice = await Refused(new(null, 50m, week, "Pão", null), new(50m, null, [3], "Mercado", null));
      Assert.Contains("“Pão” e “Mercado”", twice.Errors!["rules[1]"].Single());
      Assert.Contains("rules[0].days", (await Refused(new StatementRuleDto(null, null, [], "Pão", null))).Errors!.Keys);
      Assert.Contains("rules[0].text", (await Refused(new StatementRuleDto(null, null, week, " ", null))).Errors!.Keys);
      Assert.Contains("rules[0].maxValue", (await Refused(new StatementRuleDto(80m, 20m, week, "Pão", null))).Errors!.Keys);
      Assert.Contains("rules[0].categoryId", (await Refused(new StatementRuleDto(null, null, week, "Pão", salary.Id))).Errors!.Keys);
      Assert.Empty(await ana.Get<List<StatementRuleDto>>("statements/rules?text=LOJA%20MODELO"));

      // The rules of one workspace are nobody else's.
      await ana.Put<List<StatementRuleDto>>("statements/rules", new StatementRulesRequest("LOJA MODELO", [new(null, null, week, "Pão", null)]));
      Assert.Empty(await bia.Get<List<StatementRuleDto>>("statements/rules?text=LOJA%20MODELO"));
   }

   [Fact]
   public async Task A_statement_of_another_month_or_card_is_said_to_be_and_the_person_has_the_last_word()
   {
      var ana = await api.RegisterAsync();
      var (green, blue) = (await Card(ana, "Cartão verde"), await Card(ana, "Cartão azul"));
      foreach (var month in new[] { 5, 6 })
      {
         foreach (var (text, value) in new[] { ("Padaria", 20m), ("Farmácia", 35m), ("Livraria", 60m), ("Mercado", 210m) })
            await ana.Expense(green.Id, value + month, new DateOnly(2026, month, 10), text);
         await ana.Expense(blue.Id, 15m + month, new DateOnly(2026, month, 10), "Estacionamento");
         await ana.Expense(blue.Id, 25m + month, new DateOnly(2026, month, 10), "Lanchonete");
         await ana.Expense(blue.Id, 45m + month, new DateOnly(2026, month, 10), "Floricultura");
      }
      StatementLine[] mayOfGreen =
      [
         new(new DateOnly(2026, 4, 6), "PADARIA", 25m, "purchase", null, "1111"), new(new DateOnly(2026, 4, 11), "FARMACIA", 40m, "purchase", null, "1111"),
         new(new DateOnly(2026, 4, 18), "LIVRARIA", 65m, "purchase", null, "1111"), new(new DateOnly(2026, 4, 22), "MERCADO", 215m, "purchase", null, "1111")
      ];
      Task<ReconciliationDto> Reconcile(AccountDto card, int month, bool confirmed = false, DateOnly? printed = null) =>
         ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, month, mayOfGreen, printed, confirmed));

      Assert.Null((await Reconcile(green, 5)).Doubt);
      Assert.Equal(new StatementDoubtDto("otherInvoice", green.Id, "Cartão verde", 2026, 5, 4, 4), (await Reconcile(green, 6)).Doubt);
      Assert.Equal(new StatementDoubtDto("otherInvoice", green.Id, "Cartão verde", 2026, 5, 3, 0), (await Reconcile(blue, 5)).Doubt);
      Assert.Equal((green.Id, 5), (await Reconcile(blue, 6)).Doubt is { } both ? (both.AccountId, both.Month) : default);
      // What the invoice prints is worth more than the days of its purchases.
      Assert.Equal((green.Id, 7), (await Reconcile(green, 5, printed: new DateOnly(2026, 7, 9))).Doubt is { } dated ? (dated.AccountId, dated.Month) : default);

      // "It is this one": nothing is put in doubt again, and its lines are of the card it was sent for.
      var insisted = await Reconcile(blue, 5, confirmed: true);
      Assert.Null(insisted.Doubt);
      Assert.All(insisted.Lines, x => Assert.Equal("new", x.Status));

      // Recording it teaches whose digits those are, even for a month in which nothing is recorded yet.
      await ana.Post<StatementApplyResult>("statements/apply", new ApplyStatementRequest(green.Id, 2026, 5, [.. (await Reconcile(green, 5)).Lines.Select(x => x.Decision)]));
      StatementLine[] august = [new(new DateOnly(2026, 7, 6), "PAPELARIA", 12m, "purchase", null, "1111"), new(new DateOnly(2026, 7, 9), "SORVETERIA", 18m, "purchase", null, "1111"),
         new(new DateOnly(2026, 7, 12), "CINEMA", 44m, "purchase", null, "1111")];
      var unseen = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(blue.Id, 2026, 8, august));
      Assert.Equal((green.Id, 8), (unseen.Doubt!.AccountId, unseen.Doubt.Month));
      Assert.Null((await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(green.Id, 2026, 8, august))).Doubt);
   }

   [Fact]
   public async Task A_statement_with_little_of_what_the_invoice_has_is_asked_about()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      foreach (var (text, value) in new[] { ("Padaria", 20m), ("Farmácia", 35m), ("Livraria", 60m), ("Mercado", 210m) })
         await ana.Expense(card.Id, value, new DateOnly(2026, 5, 10), text);
      StatementLine[] lines = [new(new DateOnly(2026, 4, 6), "PADARIA", 20m, "purchase"), new(new DateOnly(2026, 4, 8), "POSTO", 150m, "purchase")];

      var asked = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, lines));
      Assert.Equal(new StatementDoubtDto("fewFound", card.Id, card.Text, 2026, 5, 4, 1), asked.Doubt);
      var confirmed = await ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, lines, Confirmed: true));
      Assert.Null(confirmed.Doubt);
      Assert.Equal(["matched", "new"], confirmed.Lines.Select(x => x.Status));
   }

   [Fact]
   public async Task The_purchases_of_another_card_in_the_same_invoice_are_not_recorded_twice()
   {
      var ana = await api.RegisterAsync();
      var (green, blue) = (await Card(ana, "Cartão verde"), await Card(ana, "Cartão azul"));
      var due = new DateOnly(2026, 5, 10);
      await ana.Expense(green.Id, 20m, due, "Padaria");
      await ana.Expense(green.Id, 35m, due, "Farmácia");
      var music = await ana.Expense(blue.Id, 22m, due, "Música");
      await ana.Expense(blue.Id, 40m, due, "Filmes");
      await ana.Expense(blue.Id, 99m, due, "Academia");
      StatementLine Line(int day, string text, decimal amount, string? ending) => new(new DateOnly(2026, 4, day), text, amount, "purchase", null, ending);
      StatementLine[] invoice =
      [
         Line(3, "PADARIA", 20m, "1111"), Line(4, "FARMACIA", 35m, "1111"), Line(5, "PAPELARIA", 12m, "1111"),
         Line(6, "MUSICA", 22m, "2222"), Line(7, "FILMES", 40m, "2222"), Line(8, "ACADEMIA", 99m, "2222"), Line(9, "JOGOS", 30m, "2222")
      ];
      Task<ReconciliationDto> Reconcile(AccountDto card, params StatementLine[] lines) =>
         ana.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, lines));

      // The purchase nobody recorded goes with the others of its digits.
      var ofGreen = await Reconcile(green, invoice);
      Assert.Null(ofGreen.Doubt);
      Assert.Equal(["matched", "matched", "new", "elsewhere", "elsewhere", "elsewhere", "elsewhere"], ofGreen.Lines.Select(x => x.Status));
      Assert.Equal((music.Id, new StatementOwnerDto(blue.Id, "Cartão azul"), "ignore"), (ofGreen.Lines[3].Entry!.Id, ofGreen.Lines[3].Owner, ofGreen.Lines[3].Decision.Action));
      Assert.Null(ofGreen.Lines[6].Entry);
      Assert.Equal((4, 67m, 55m), (ofGreen.Summary.Elsewhere, ofGreen.Summary.StatementTotal, ofGreen.Summary.InvoiceTotal));
      Assert.Equal(["elsewhere", "elsewhere", "elsewhere", "matched", "matched", "matched", "new"], (await Reconcile(blue, invoice)).Lines.Select(x => x.Status));

      // Without digits, as in a file of the bank, what is recorded there still says it.
      var plain = await Reconcile(green, [.. invoice.Select(x => x with { Card = null })]);
      Assert.Equal(["matched", "matched", "new", "elsewhere", "elsewhere", "elsewhere", "new"], plain.Lines.Select(x => x.Status));

      // One purchase alike in both cards is a coincidence.
      Assert.Equal(["matched", "new"], (await Reconcile(green, Line(3, "PADARIA", 20m, null), Line(6, "MUSICA", 22m, null))).Lines.Select(x => x.Status));

      // Only the digits of what was recorded here are learned here.
      await ana.Post<StatementApplyResult>("statements/apply", new ApplyStatementRequest(green.Id, 2026, 5, [.. ofGreen.Lines.Select(x => x.Decision)]));
      Assert.Equal(["elsewhere", "new"], (await ana.Post<ReconciliationDto>("statements/reconcile",
         new ReconcileStatementRequest(blue.Id, 2026, 6, [new(new DateOnly(2026, 5, 5), "PAPELARIA", 12m, "purchase", null, "1111"), new(new DateOnly(2026, 5, 6), "JOGOS", 30m, "purchase", null, "2222")]))).Lines.Select(x => x.Status));
   }

   [Fact]
   public async Task What_the_statement_does_not_have_can_be_removed_and_a_line_recorded_as_still_open()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      var due = new DateOnly(2026, 5, 10);
      var gym = await ana.Expense(card.Id, 99m, due, "Academia");
      var phone = await ana.Expense(card.Id, 80m, due, "Conta de celular", paid: true);

      var missing = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/apply", new ApplyStatementRequest(card.Id, 2026, 5, [new StatementDecision("remove")]));
      Assert.Contains("decisions[0].entryId", missing.Errors!.Keys);

      var applied = await ana.Post<StatementApplyResult>("statements/apply", new ApplyStatementRequest(card.Id, 2026, 5,
      [
         new StatementDecision("remove", gym.Id),
         new StatementDecision("update", phone.Id, "TELEFONICA", Paid: false),
         new StatementDecision("create", null, "LIVRARIA", Text: "Livro", Value: 60m, Paid: false)
      ]));
      Assert.Equal((1, 1, 1), (applied.Removed, applied.Updated, applied.Created));
      Assert.Equal([("Conta de celular", false), ("Livro", false)], applied.Invoice!.Entries!.Select(x => (x.Text, x.Paid)).Order());

      // One undo brings all of it back.
      await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest(null, applied.OperationId, false));
      var invoice = await ana.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/5");
      Assert.Equal([("Academia", false), ("Conta de celular", true)], invoice.Entries!.Select(x => (x.Text, x.Paid)).Order());
   }

   [Fact]
   public async Task An_agent_with_a_writing_token_reconciles_under_its_own_operation_and_a_reader_cannot()
   {
      var ana = await api.RegisterAsync();
      var card = await Card(ana);
      var writer = api.Anonymous();
      writer.UseToken((await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Agente", CanWrite: true))).Secret);
      var reader = api.Anonymous();
      reader.UseToken((await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Leitor"))).Secret);

      writer.Operation("fatura-2026-05", "Fatura de maio conferida pelo agente");
      var parsed = await writer.Post<ParsedStatement>("statements/parse", new ParseStatementRequest(Statement, 2026, 5));
      var reconciliation = await writer.Post<ReconciliationDto>("statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, parsed.Lines));
      var applied = await writer.Post<StatementApplyResult>("statements/apply",
         new ApplyStatementRequest(card.Id, 2026, 5, [.. reconciliation.Lines.Select(x => x.Decision)]));

      Assert.Equal(("fatura-2026-05", 3), (applied.OperationId, applied.Created));
      var record = Assert.Single((await ana.Get<Paged<AuditDto>>("workspace/audit?operationId=fatura-2026-05")).Items);
      Assert.Equal(("apiToken", "Fatura de maio conferida pelo agente", 3), (record.Actor, record.OperationNote, record.Changes));

      await reader.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "statements/parse", new ParseStatementRequest(Statement));
      await reader.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "statements/apply", new ApplyStatementRequest(card.Id, 2026, 5, [new StatementDecision("ignore")]));
      Assert.Equal(3, (await reader.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/5")).EntryCount);
   }

   [Fact]
   public async Task What_does_not_make_sense_is_refused_and_nothing_is_applied()
   {
      var ana = await api.RegisterAsync();
      var bia = await api.RegisterAsync("Bia");
      var card = await Card(ana);
      var other = await Card(ana, "Outro cartão");
      var elsewhere = await ana.Expense(other.Id, 10m, new DateOnly(2026, 5, 10), "De outro cartão");

      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/parse", new ParseStatementRequest("  "));
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/reconcile", new ReconcileStatementRequest(card.Id, 2026, 5, []));
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/reconcile",
         new ReconcileStatementRequest(999_999, 2026, 5, [new StatementLine(new DateOnly(2026, 4, 2), "X", 1m, "purchase")]));

      var problem = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/apply", new ApplyStatementRequest(card.Id, 2026, 5,
      [
         new StatementDecision("create", Text: "Sem valor"),
         new StatementDecision("apagar"),
         new StatementDecision("settle")
      ]));
      Assert.Equal(["decisions[0].value", "decisions[1].action", "decisions[2].entryId"], problem.Errors!.Keys.Order());

      // One bad decision refuses the round: the good one before it is not kept.
      var mixed = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/apply", new ApplyStatementRequest(card.Id, 2026, 5,
      [
         new StatementDecision("create", Text: "Fica para trás", Value: 5m),
         new StatementDecision("settle", elsewhere.Id)
      ]));
      Assert.Contains("decisions[1].entryId", mixed.Errors!.Keys);
      Assert.Equal(0, (await ana.Get<InvoiceDto>($"accounts/{card.Id}/invoices/2026/5")).EntryCount);

      // Another workspace does not see the card.
      await bia.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "statements/apply", new ApplyStatementRequest(card.Id, 2026, 5, [new StatementDecision("ignore")]));
   }

   [Fact]
   public async Task A_statement_may_be_sent_as_a_file_in_csv_ofx_or_pdf()
   {
      var ana = await api.RegisterAsync();

      var csv = await Upload(ana, "fatura.csv", Encoding.Latin1.GetBytes("Data;Descrição;Valor\n03/04/2026;PADARIA SÃO JOÃO;23,90\n05/04/2026;POSTO DA ESQUINA;200,00\n"));
      Assert.Equal(("csv", 223.90m), (csv.Format, csv.Total));
      Assert.Equal("PADARIA SÃO JOÃO", csv.Lines[0].Description);

      var ofx = await Upload(ana, "extrato.ofx", Encoding.UTF8.GetBytes("<OFX><STMTTRN><DTPOSTED>20260403<TRNAMT>-23.90<MEMO>PADARIA ESTRELA</STMTTRN></OFX>"));
      Assert.Equal(("ofx", 1, 23.90m), (ofx.Format, ofx.Lines.Count, ofx.Total));

      var pdf = await Upload(ana, "fatura.pdf", Pdf("FATURA CARTAO EXEMPLO", "03/04 PADARIA ESTRELA 0123 23,90", "07/04 LIVRARIA EXEMPLO PARCELA 02/05 60,00", "TOTAL 83,90"), year: 2026, month: 5);
      Assert.Equal(("pdf", 83.90m, 2), (pdf.Format, pdf.Total, pdf.Skipped));
      Assert.Equal([(new DateOnly(2026, 4, 3), "PADARIA ESTRELA 0123"), (new DateOnly(2026, 4, 7), "LIVRARIA EXEMPLO")], pdf.Lines.Select(x => (x.Date, x.Description)));

      // The file itself as the body, the way a script would send it.
      using var raw = await ana.Send(HttpMethod.Post, "statements/parse?year=2026&month=5", "data,descricao,valor\n03/04,Padaria Estrela,\"23,90\"\n05/04,Posto da Esquina,\"200,00\"\n");
      Assert.True(raw.IsSuccessStatusCode, await raw.Content.ReadAsStringAsync());
      var sent = (await raw.Content.ReadFromJsonAsync<ParsedStatement>(ApiSession.Json))!;
      Assert.Equal(("csv", 223.90m, new DateOnly(2026, 4, 3)), (sent.Format, sent.Total, sent.Lines[0].Date));

      // Something that says it is a PDF and is not.
      using var broken = await Send(ana, "fatura.pdf", Encoding.ASCII.GetBytes("%PDF-1.7 isto não é um PDF"));
      Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
      Assert.Contains("file", (await broken.Content.ReadFromJsonAsync<Problem>(ApiSession.Json))!.Errors!.Keys);
   }

   private static async Task<ParsedStatement> Upload(ApiSession session, string name, byte[] content, int? year = null, int? month = null)
   {
      using var response = await Send(session, name, content, year, month);
      Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
      return (await response.Content.ReadFromJsonAsync<ParsedStatement>(ApiSession.Json))!;
   }

   private static Task<HttpResponseMessage> Send(ApiSession session, string name, byte[] content, int? year = null, int? month = null)
   {
      var file = new ByteArrayContent(content);
      file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
      var form = new MultipartFormDataContent { { file, "file", name } };
      if (year.HasValue) form.Add(new StringContent(year.Value.ToString()), "year");
      if (month.HasValue) form.Add(new StringContent(month.Value.ToString()), "month");
      return session.Http.PostAsync("/api/v1/statements/parse", form);
   }

   private static byte[] Pdf(params string[] lines)
   {
      var builder = new PdfDocumentBuilder();
      var page = builder.AddPage(PageSize.A4);
      var font = builder.AddStandard14Font(Standard14Font.Helvetica);
      for (var i = 0; i < lines.Length; i++) page.AddText(lines[i], 10, new PdfPoint(40, 780 - i * 18), font);
      return builder.Build();
   }
}
