using System.Net;
using CashFlow.Application.Entries;
using CashFlow.Application.Patterns;
using CashFlow.Application.Recurrences;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class EntryTests(ApiFactory api)
{
   private static readonly DateOnly March10 = new(2026, 3, 10);

   [Fact]
   public async Task The_month_statement_carries_a_running_balance()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      await ana.Income(account.Id, 1000m, new DateOnly(2026, 2, 5), paid: true);
      await ana.Expense(account.Id, 300m, new DateOnly(2026, 3, 5), "Aluguel", paid: true);
      await ana.Expense(account.Id, 120m, March10, "Energia");

      var march = await ana.Month(March10, account.Id);
      Assert.Equal(1000m, march.OpeningBalance);
      Assert.Equal(420m, march.Expense);
      Assert.Equal(120m, march.PendingExpense);
      Assert.Equal(700m, march.ClosingBalance);
      Assert.Equal(580m, march.ProjectedBalance);
      Assert.Equal([700m, 580m], march.Entries.Select(x => x.Balance!.Value));
      Assert.Equal([700m, 700m], march.Entries.Select(x => x.PaidBalance!.Value));
   }

   [Fact]
   public async Task Paying_an_entry_moves_it_to_the_pay_date_and_into_the_account_balance()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var bill = await ana.Expense(account.Id, 200m, March10, "Internet");
      Assert.Equal((0m, -200m), await Position(ana, account.Id));

      // Paid only in April: the money leaves in April, and the March statement no longer lists it.
      var paid = await ana.Post<EntryDto>($"entries/{bill.Id}/pay", new { payDate = "2026-04-02" });
      Assert.Equal(new DateOnly(2026, 4, 2), paid.Date);
      Assert.Equal(March10, paid.DueDate);
      Assert.Equal((-200m, 0m), await Position(ana, account.Id));
      Assert.Empty((await ana.Month(March10, account.Id)).Entries);
      Assert.Single((await ana.Month(new DateOnly(2026, 4, 1), account.Id)).Entries);

      var unpaid = await ana.Post<EntryDto>($"entries/{bill.Id}/unpay");
      Assert.Equal(March10, unpaid.Date);
      Assert.Equal((0m, -200m), await Position(ana, account.Id));
   }

   [Fact]
   public async Task Changing_account_value_and_date_keeps_every_balance_right()
   {
      var ana = await api.RegisterAsync();
      var first = await ana.Account("Primeira");
      var second = await ana.Account("Segunda");
      var entry = await ana.Expense(first.Id, 50m, March10, paid: true);

      await ana.Put<EntryDto>($"entries/{entry.Id}", new EntryInput(EntryType.Expense, "Mercado", 75m, new DateOnly(2026, 5, 2), second.Id, Paid: true));
      Assert.Equal((0m, 0m), await Position(ana, first.Id));
      Assert.Equal((-75m, 0m), await Position(ana, second.Id));
      Assert.Equal(0m, (await ana.Month(March10, second.Id)).Expense);
      Assert.Equal(75m, (await ana.Month(new DateOnly(2026, 5, 1), second.Id)).Expense);

      await ana.Call(HttpMethod.Delete, $"entries/{entry.Id}");
      Assert.Equal((0m, 0m), await Position(ana, second.Id));
   }

   [Fact]
   public async Task A_recurring_entry_schedules_its_occurrences_numbered()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Academia");
      await ana.Expense(account.Id, 90m, new DateOnly(2026, 1, 31), "Mensalidade", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 6));

      var series = (await ana.Get<EntrySearchResult>("entries?text=Mensalidade&sort=date")).Items;
      Assert.Equal(6, series.Count);
      Assert.Equal(Enumerable.Range(1, 6).Select(x => (short?)x), series.Select(x => x.RecurrenceItem));
      Assert.All(series, x => Assert.Equal((short?)6, x.RecurrenceTotal));
      Assert.Equal(new DateOnly(2026, 2, 28), series[1].DueDate);
      Assert.Equal(new DateOnly(2026, 3, 31), series[2].DueDate);

      var listed = Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.Equal(6, listed.Remaining);
      Assert.Equal(540m, listed.RemainingValue);
      Assert.False(listed.OpenEnded);
   }

   [Fact]
   public async Task A_purchase_can_be_split_in_installments_that_add_up_to_the_total()
   {
      var ana = await api.RegisterAsync();
      var card = await ana.Account("Cartão", AccountType.CreditCard);
      var category = await ana.Category("Eletrônicos");
      await ana.Expense(card.Id, 100m, March10, "Fone", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 3, SplitTotal: true));

      var installments = (await ana.Get<EntrySearchResult>("entries?text=Fone&sort=date")).Items;
      Assert.Equal([33.34m, 33.33m, 33.33m], installments.Select(x => x.Value));
   }

   [Fact]
   public async Task Changing_from_one_occurrence_on_reaches_only_the_following_pending_ones()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Assinaturas");
      await ana.Expense(account.Id, 30m, new DateOnly(2026, 1, 15), "Streaming", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 5));
      var series = (await ana.Get<EntrySearchResult>("entries?text=Streaming&sort=date")).Items;

      await ana.Put<EntryDto>($"entries/{series[2].Id}?scope=future",
         new EntryInput(EntryType.Expense, "Streaming família", 45m, new DateOnly(2026, 3, 20), account.Id, category.Id));

      var changed = (await ana.Get<EntrySearchResult>("entries?text=Streaming&sort=date")).Items;
      Assert.Equal([30m, 30m, 45m, 45m, 45m], changed.Select(x => x.Value));
      Assert.Equal(["Streaming", "Streaming", "Streaming família", "Streaming família", "Streaming família"], changed.Select(x => x.Text));
      Assert.Equal(new DateOnly(2026, 5, 20), changed[4].DueDate);

      // Removing from the fourth on leaves a series of three, renumbered.
      await ana.Call(HttpMethod.Delete, $"entries/{changed[3].Id}?scope=future");
      var left = (await ana.Get<EntrySearchResult>("entries?text=Streaming&sort=date")).Items;
      Assert.Equal(3, left.Count);
      Assert.All(left, x => Assert.Equal((short?)3, x.RecurrenceTotal));
   }

   [Fact]
   public async Task An_open_ended_bill_is_scheduled_a_year_ahead_until_it_is_ended()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Aluguel da casa");
      var today = DateOnly.FromDateTime(DateTime.Today);
      await ana.Expense(account.Id, 1500m, today.AddDays(-40), "Aluguel", category.Id, paid: true, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 0));

      var series = Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.True(series.OpenEnded);
      Assert.Equal(12, series.Total);
      Assert.Equal(1500m, series.MonthlyValue);

      // Ending it drops what was scheduled from today on; what is already due stays to be settled.
      await ana.Call(HttpMethod.Post, $"recurrences/{series.Id}/end");
      var kept = (await ana.Get<EntrySearchResult>("entries?text=Aluguel")).Items;
      Assert.Equal(2, kept.Count);
      Assert.All(kept, x => Assert.True(x.Paid || x.DueDate < today));
      var ended = Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.Equal((false, 2, 1), (ended.OpenEnded, ended.Total, ended.Remaining));
   }

   [Fact]
   public async Task The_category_must_match_the_type_and_the_account_must_exist()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var salary = await ana.Category("Bônus", EntryType.Income);

      var wrongCategory = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries",
         new EntryInput(EntryType.Expense, "Mercado", 10m, March10, account.Id, salary.Id));
      Assert.Contains("categoryId", wrongCategory.Errors!.Keys);

      var wrongAccount = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Mercado", 10m, March10, 987654321));
      Assert.Contains("accountId", wrongAccount.Errors!.Keys);

      var zero = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Mercado", 0m, March10, account.Id));
      Assert.Contains("value", zero.Errors!.Keys);
   }

   [Fact]
   public async Task Descriptions_are_remembered_with_their_category_and_last_value()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Padaria");
      var first = await ana.Expense(account.Id, 12m, March10, "Pão de queijo", category.Id);
      var second = await ana.Expense(account.Id, 15m, March10.AddDays(1), "Pão de queijo", category.Id);

      var suggestion = Assert.Single(await ana.Get<List<PatternSuggestion>>("patterns?type=expense&text=queijo"));
      Assert.Equal(("Pão de queijo", category.Id, 2, 15m, account.Id), (suggestion.Text, suggestion.CategoryId, suggestion.Count, suggestion.LastValue!.Value, suggestion.LastAccountId!.Value));

      // A description nobody uses any more is forgotten.
      await ana.Post<BulkResult>("entries/bulk-delete", new { ids = new[] { first.Id, second.Id } });
      Assert.Empty(await ana.Get<List<PatternSuggestion>>("patterns?type=expense&text=queijo"));
   }

   [Fact]
   public async Task The_search_combines_filters_and_totals_every_match()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var food = await ana.Category("Comida");
      var market = await ana.Category("Feira", parentId: food.Id);
      await ana.Expense(account.Id, 10m, March10, "Feira de sábado", market.Id, paid: true);
      await ana.Expense(account.Id, 20m, March10.AddDays(7), "Feira de sábado", market.Id);
      await ana.Expense(account.Id, 99m, March10, "Sem categoria");
      await ana.Income(account.Id, 500m, March10, "Freela");

      var byParent = await ana.Get<EntrySearchResult>($"entries?categoryIds={food.Id}&pageSize=1");
      Assert.Equal((2, 30m, 1), (byParent.Total, byParent.Expense, byParent.Items.Count));

      Assert.Equal(1, (await ana.Get<EntrySearchResult>($"entries?categoryIds={food.Id}&paid=false")).Total);
      Assert.Equal(1, (await ana.Get<EntrySearchResult>("entries?uncategorized=true&type=expense")).Total);
      Assert.Equal(500m, (await ana.Get<EntrySearchResult>("entries?type=income")).Income);
      Assert.Equal(2, (await ana.Get<EntrySearchResult>("entries?text=sábado feira")).Total);
      Assert.Equal(1, (await ana.Get<EntrySearchResult>("entries?minValue=50&maxValue=100")).Total);
      Assert.Equal(1, (await ana.Get<EntrySearchResult>("entries?from=2026-03-15&to=2026-03-31")).Total);
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, "entries?type=despesa");
   }

   [Fact]
   public async Task The_facets_count_what_each_account_and_category_would_bring()
   {
      var ana = await api.RegisterAsync();
      var bank = await ana.Account("Conta");
      var pocket = await ana.Account("Bolso");
      var food = await ana.Category("Comida");
      var market = await ana.Category("Feira", parentId: food.Id);
      await ana.Expense(bank.Id, 10m, March10, "Feira de sábado", market.Id);
      await ana.Expense(bank.Id, 20m, March10, "Padaria", food.Id);
      await ana.Expense(pocket.Id, 30m, March10, "Feira da esquina", market.Id);
      await ana.Expense(pocket.Id, 99m, March10, "Sem categoria");

      var all = await ana.Get<EntryFacets>("entries/facets");
      Assert.Equal([(bank.Id, 2), (pocket.Id, 2)], all.Accounts.OrderBy(x => x.Id).Select(x => (x.Id, x.Count)));
      Assert.Equal([(food.Id, 1), (market.Id, 2)], all.Categories.OrderBy(x => x.Id).Select(x => (x.Id, x.Count)));
      Assert.Equal(1, all.Uncategorized);

      // The other filters narrow both lists; the filter of a list does not narrow the list itself.
      var feira = await ana.Get<EntryFacets>($"entries/facets?text=feira&accountIds={bank.Id}");
      Assert.Equal(2, feira.Accounts.Count);
      Assert.Equal((market.Id, 1), Assert.Single(feira.Categories.Select(x => (x.Id, x.Count))));
      Assert.Equal(0, feira.Uncategorized);

      var loose = await ana.Get<EntrySearchResult>($"entries?categoryIds=0&categoryIds={food.Id}");
      Assert.Equal(4, loose.Total);
      Assert.Equal("Sem categoria", Assert.Single((await ana.Get<EntrySearchResult>("entries?categoryIds=0")).Items).Text);
   }

   [Fact]
   public async Task The_search_text_is_data_never_sql()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      await ana.Expense(account.Id, 10m, March10, "O'Reilly; DROP TABLE v6_dataEntries --");

      var found = await ana.Get<EntrySearchResult>("entries?text=" + Uri.EscapeDataString("O'Reilly; DROP TABLE"));
      Assert.Equal(1, found.Total);
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries?text=" + Uri.EscapeDataString("' OR 1=1 --"))).Total);
   }

   [Fact]
   public async Task A_transfer_moves_money_between_accounts_without_counting_as_income_or_expense()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var savings = await ana.Account("Poupança", AccountType.Investment);
      await ana.Income(checking.Id, 1000m, March10, paid: true);

      var transfer = await ana.Post<TransferDto>("transfers", new TransferInput(checking.Id, savings.Id, 400m, March10));
      Assert.Equal((600m, 0m), await Position(ana, checking.Id));
      Assert.Equal((400m, 0m), await Position(ana, savings.Id));

      var everything = await ana.Month(March10);
      Assert.Equal((1000m, 0m, 1000m), (everything.Income, everything.Expense, everything.ClosingBalance));
      Assert.Equal(400m, (await ana.Month(March10, checking.Id)).Expense);
      Assert.Contains((await ana.Month(March10, savings.Id)).Entries, x => x.Text == "Transferência de Corrente" && x.TransferId == transfer.Id);

      await ana.Put<TransferDto>($"transfers/{transfer.Id}", new TransferInput(checking.Id, savings.Id, 250m, March10.AddDays(1)));
      Assert.Equal((750m, 0m), await Position(ana, checking.Id));
      Assert.Equal((250m, 0m), await Position(ana, savings.Id));

      await ana.Call(HttpMethod.Delete, $"transfers/{transfer.Id}");
      Assert.Equal((1000m, 0m), await Position(ana, checking.Id));
      Assert.Equal((0m, 0m), await Position(ana, savings.Id));
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "transfers", new TransferInput(checking.Id, checking.Id, 1m, March10));
   }

   private static async Task<(decimal Balance, decimal Pending)> Position(ApiSession session, long accountId)
   {
      var account = await session.AccountState(accountId);
      return (account.Balance, account.Pending);
   }
}
