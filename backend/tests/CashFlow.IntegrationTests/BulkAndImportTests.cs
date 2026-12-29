using System.Net;
using CashFlow.Application.Accounts;
using CashFlow.Application.Categories;
using CashFlow.Application.Entries;
using CashFlow.Application.Import;
using CashFlow.Application.Recurrences;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class BulkEditTests(ApiFactory api)
{
   private static readonly DateOnly Day = new(2026, 6, 10);

   [Fact]
   public async Task Many_entries_change_category_account_and_state_in_one_go()
   {
      var ana = await api.RegisterAsync();
      var wallet = await ana.Account("Carteira antiga");
      var bank = await ana.Account("Banco novo");
      var category = await ana.Category("Farmácia");
      var ids = new List<long>();
      for (var i = 0; i < 5; i++) ids.Add((await ana.Expense(wallet.Id, 10m, Day.AddDays(i), $"Remédio {i}")).Id);

      var result = await ana.Post<BulkResult>("entries/bulk-update", new
      {
         ids,
         changes = new BulkChanges { CategoryId = category.Id, AccountId = bank.Id, Paid = true }
      });

      Assert.Equal((5, 5, 0), (result.Requested, result.Affected, result.Skipped));
      var changed = (await ana.Get<EntrySearchResult>($"entries?accountIds={bank.Id}")).Items;
      Assert.Equal(5, changed.Count);
      Assert.All(changed, x => Assert.True(x.Paid && x.CategoryId == category.Id && x.PayDate == x.DueDate));
      Assert.Equal(-50m, (await ana.AccountState(bank.Id)).Balance);
      Assert.Equal(0m, (await ana.AccountState(wallet.Id)).Pending);
      Assert.Equal(5, (await ana.Get<List<CategoryDto>>("categories")).Single(x => x.Id == category.Id).EntryCount);
   }

   [Fact]
   public async Task Dates_shift_values_scale_and_texts_are_replaced()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var a = await ana.Expense(account.Id, 100m, Day, "Plano Vivo 2025");
      var b = await ana.Expense(account.Id, 200m, Day.AddDays(1), "Seguro vivo 2025");

      await ana.Post<BulkResult>("entries/bulk-update", new
      {
         ids = new[] { a.Id, b.Id },
         changes = new BulkChanges { ShiftMonths = 1, ShiftDays = 2, ValueFactor = 1.1m, FindText = "2025", ReplaceText = "2026" }
      });

      var changed = (await ana.Get<EntrySearchResult>("entries?text=2026&sort=date")).Items;
      Assert.Equal([("Plano Vivo 2026", 110m, new DateOnly(2026, 7, 12)), ("Seguro vivo 2026", 220m, new DateOnly(2026, 7, 13))],
         changed.Select(x => (x.Text, x.Value, x.DueDate)));
      Assert.Equal(0m, (await ana.Month(Day, account.Id)).Expense);
      Assert.Equal(330m, (await ana.Month(new DateOnly(2026, 7, 1), account.Id)).Expense);
   }

   [Fact]
   public async Task Transfers_only_follow_changes_that_keep_their_two_sides_coherent()
   {
      var ana = await api.RegisterAsync();
      var from = await ana.Account("Origem");
      var to = await ana.Account("Destino");
      var category = await ana.Category("Diversos");
      var expense = await ana.Expense(from.Id, 10m, Day);
      var transfer = await ana.Post<TransferDto>("transfers", new TransferInput(from.Id, to.Id, 300m, Day));

      // A category makes no sense on a transfer: it is skipped and reported, the expense is changed.
      var categorised = await ana.Post<BulkResult>("entries/bulk-update", new
      {
         ids = new[] { expense.Id, transfer.ExpenseEntryId },
         changes = new BulkChanges { CategoryId = category.Id }
      });
      Assert.Equal((1, 1), (categorised.Affected, categorised.Skipped));
      Assert.Single(categorised.Warnings);

      // Moving one side moves the other along, even though only one was selected.
      await ana.Post<BulkResult>("entries/bulk-update", new { ids = new[] { transfer.ExpenseEntryId }, changes = new BulkChanges { ShiftDays = 30 } });
      var moved = await ana.Get<TransferDto>($"transfers/{transfer.Id}");
      Assert.Equal(Day.AddDays(30), moved.Date);
      Assert.Equal(Day.AddDays(30), (await ana.Get<EntryDto>($"entries/{transfer.IncomeEntryId}")).Date);
   }

   [Fact]
   public async Task Deleting_in_bulk_takes_whole_transfers_and_fixes_the_balances()
   {
      var ana = await api.RegisterAsync();
      var from = await ana.Account("Origem");
      var to = await ana.Account("Destino");
      var expense = await ana.Expense(from.Id, 10m, Day, paid: true);
      var transfer = await ana.Post<TransferDto>("transfers", new TransferInput(from.Id, to.Id, 300m, Day));

      var result = await ana.Post<BulkResult>("entries/bulk-delete", new { ids = new[] { expense.Id, transfer.IncomeEntryId, 999_999_999L } });
      Assert.Equal((3, 2, 1), (result.Requested, result.Affected, result.Skipped));
      Assert.Equal(0, (await ana.Get<EntrySearchResult>($"entries?accountIds={from.Id}&accountIds={to.Id}")).Total);
      Assert.Equal(0m, (await ana.AccountState(from.Id)).Balance);
      Assert.Equal(0m, (await ana.AccountState(to.Id)).Balance);
   }

   [Fact]
   public async Task A_bulk_change_is_all_or_nothing()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var entry = await ana.Expense(account.Id, 10m, Day);

      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries/bulk-update", new { ids = new[] { entry.Id }, changes = new BulkChanges { AccountId = 987654321 } });
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries/bulk-update", new { ids = new[] { entry.Id }, changes = new BulkChanges() });
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries/bulk-update", new { ids = Array.Empty<long>(), changes = new BulkChanges { Paid = true } });
      Assert.False((await ana.Get<EntryDto>($"entries/{entry.Id}")).Paid);
   }
}

[Collection(ApiCollection.Name)]
public class ImportTests(ApiFactory api)
{
   // Synthetic data in the layout of the real extraction: quoted text, NULLs, a transfer, a series and nested categories.
   private const string File = """"
      CategoryText,Description,DueDate,Value,IsPaid,AccountsText,AccountsType,AccountsDueDay,AccountsActive,RecurrencyID,RecurrencyItem,RecurrencyTotal,PatternID,TransferID
      Trabalho / Salários,Salário,2025-01-05 00:00:00.0000000,5000.00,1,Banco Azul,1,NULL,1,NULL,NULL,NULL,10,NULL
      Moradia / Energia,Conta de luz,2025-01-10 00:00:00.0000000,-180.55,1,Banco Azul,1,NULL,1,NULL,NULL,NULL,11,NULL
      Lazer,"Revista ""Batman, Ano Um""",2025-01-12 15:00:00.0000000,-35.90,1,Cartão Roxo,2,7,1,NULL,NULL,NULL,12,NULL
      Educação / Cursos,Curso de inglês,2025-01-15 00:00:00.0000000,-250.00,1,Cartão Roxo,2,7,1,77,1,3,13,NULL
      Educação / Cursos,Curso de inglês,2025-02-15 00:00:00.0000000,-250.00,0,Cartão Roxo,2,7,1,77,2,3,13,NULL
      Educação / Cursos,Curso de inglês,2025-03-15 00:00:00.0000000,-250.00,0,Cartão Roxo,2,7,1,77,3,3,13,NULL
      NULL,Transferência para Poupança,2025-01-20 00:00:00.0000000,-1000.00,1,Banco Azul,1,NULL,1,NULL,NULL,NULL,NULL,abc123
      NULL,Transferência de Banco Azul,2025-01-20 00:00:00.0000000,1000.00,1,Poupança,3,NULL,0,NULL,NULL,NULL,NULL,abc123
      NULL,Linha sem valor,2025-01-21 00:00:00.0000000,0,1,Banco Azul,1,NULL,1,NULL,NULL,NULL,NULL,NULL

      """";

   [Fact]
   public async Task A_dry_run_reports_what_would_be_created_and_creates_nothing()
   {
      var ana = await api.RegisterAsync();
      var preview = await ana.Post<ImportResult>("import/entries?dryRun=true", File);

      Assert.True(preview.DryRun);
      Assert.Equal((9, 8, 1), (preview.Rows, preview.Entries, preview.Skipped));
      // Four of the seven category paths already exist in the starter set of a new workspace.
      Assert.Equal((3, 3, 4, 1, 1), (preview.Accounts, preview.Categories, preview.Patterns, preview.Recurrences, preview.Transfers));
      Assert.Single(preview.Warnings);
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries")).Total);
   }

   [Fact]
   public async Task The_file_becomes_accounts_categories_series_transfers_and_balances()
   {
      var ana = await api.RegisterAsync();
      var result = await ana.Post<ImportResult>("import/entries", File);
      Assert.Equal((8, new DateOnly(2025, 1, 5), new DateOnly(2025, 3, 15)), (result.Entries, result.From!.Value, result.To!.Value));

      var accounts = await ana.Get<List<AccountDto>>("accounts");
      var bank = accounts.Single(x => x.Text == "Banco Azul");
      var card = accounts.Single(x => x.Text == "Cartão Roxo");
      var savings = accounts.Single(x => x.Text == "Poupança");
      Assert.Equal(3819.45m, bank.Balance);
      Assert.Equal((AccountType.CreditCard, (short?)7, -285.90m, -500m), (card.Type, card.DueDay, card.Balance, card.Pending));
      Assert.Equal((false, 1000m), (savings.Active, savings.Balance));

      var categories = await ana.Get<List<CategoryDto>>("categories");
      Assert.Contains(categories, x => x.HierarchyText == "Moradia / Energia" && x.EntryCount == 1);
      Assert.Contains(categories, x => x.HierarchyText == "Trabalho / Salários" && x.Type == EntryType.Income);

      var quoted = Assert.Single((await ana.Get<EntrySearchResult>("entries?text=Batman")).Items);
      Assert.Equal("Revista \"Batman, Ano Um\"", quoted.Text);

      var series = Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.Equal((RecurrenceType.Monthly, 3, 2, 500m), (series.Frequency, series.Total, series.Remaining, series.RemainingValue));

      var transferLeg = (await ana.Get<EntrySearchResult>("entries?transfers=true")).Items;
      Assert.Equal(2, transferLeg.Count);
      Assert.Single(transferLeg.Select(x => x.TransferId).Distinct());
      await ana.Get<TransferDto>($"transfers/{transferLeg[0].TransferId}");
   }

   [Fact]
   public async Task What_is_exported_can_be_imported_back()
   {
      var ana = await api.RegisterAsync();
      await ana.Post<ImportResult>("import/entries", File);
      var exported = await (await ana.Send(HttpMethod.Get, "entries/export")).Content.ReadAsStringAsync();
      Assert.StartsWith(string.Join(',', CsvLayout.Columns), exported.TrimStart('\uFEFF'));

      var bruno = await api.RegisterAsync("Bruno");
      var result = await bruno.Post<ImportResult>("import/entries", exported);
      Assert.Equal((8, 0, 3, 1), (result.Entries, result.Skipped, result.Accounts, result.Transfers));
      Assert.Equal(
         (await ana.Get<List<AccountDto>>("accounts")).Where(x => x.EntryCount > 0).Select(x => (x.Text, x.Balance, x.Pending)).Order(),
         (await bruno.Get<List<AccountDto>>("accounts")).Where(x => x.EntryCount > 0).Select(x => (x.Text, x.Balance, x.Pending)).Order());
   }

   [Fact]
   public async Task An_account_out_of_use_takes_no_new_entry_and_an_import_still_brings_its_history()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var old = await ana.Account("Conta antiga");
      var day = new DateOnly(2026, 3, 10);
      var kept = await ana.Expense(old.Id, 50m, day, "Assinatura");
      var elsewhere = await ana.Expense(checking.Id, 20m, day);
      var health = await ana.Category("Treino");
      var bill = await ana.Expense(old.Id, 30m, day, "Academia", health.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 2));
      await ana.Call(HttpMethod.Put, $"accounts/{old.Id}", new AccountInput("Conta antiga", AccountType.Bank, Active: false));

      // Nothing new is written to it: an entry, a transfer, an entry brought from another account, more of a series.
      var refused = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Mercado", 10m, day, old.Id));
      Assert.Contains("accountId", refused.Errors!.Keys);
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "transfers", new TransferInput(checking.Id, old.Id, 100m, day));
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Put, $"entries/{elsewhere.Id}", new EntryInput(EntryType.Expense, "Mercado", 20m, day, old.Id));
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Put, $"recurrences/{bill.RecurrenceId}", new { count = 5 });

      // What it has is still changed where it is.
      await ana.Call(HttpMethod.Put, $"entries/{kept.Id}", new EntryInput(EntryType.Expense, "Assinatura", 55m, day, old.Id));

      // An import brings history, and history lives in accounts out of use too.
      var result = await ana.Post<ImportResult>("import/entries", """
         CategoryText,Description,DueDate,Value,IsPaid,AccountsText,AccountsType,AccountsDueDay,AccountsActive,RecurrencyID,RecurrencyItem,RecurrencyTotal,PatternID,TransferID
         Lazer,Cinema,2020-10-20 00:00:00.0000000,-40.00,1,Conta antiga,1,NULL,0,NULL,NULL,NULL,20,NULL
         Lazer,Teatro,2019-05-02 00:00:00.0000000,-60.00,1,Cartão encerrado,2,7,0,NULL,NULL,NULL,21,NULL

         """);
      Assert.Equal((2, 1), (result.Entries, result.Accounts));
      var accounts = await ana.Get<List<AccountDto>>("accounts");
      Assert.Equal(4, accounts.Single(x => x.Id == old.Id).EntryCount);
      Assert.Equal((false, 1), accounts.Where(x => x.Text == "Cartão encerrado").Select(x => (x.Active, x.EntryCount)).Single());
   }

   [Fact]
   public async Task A_file_in_another_layout_is_refused_naming_what_is_missing()
   {
      var ana = await api.RegisterAsync();
      var problem = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "import/entries", "Data,Descrição,Valor\n2025-01-01,Mercado,-10\n");
      Assert.Contains("CategoryText", problem.Title);
   }
}
