using System.Net;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Abstractions;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Auditing;
using CashFlow.Application.Budgets;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Import;
using CashFlow.Application.Recurrences;
using CashFlow.Application.Transfers;
using CashFlow.Application.Workspaces;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuditOperationsTests(ApiFactory api)
{
   private static readonly DateOnly Day = new(2026, 5, 12);

   [Fact]
   public async Task Calls_that_share_an_operation_id_form_one_round()
   {
      var ana = await api.RegisterAsync("Ana");
      var account = await ana.Account("Conta");

      ana.Operation("fatura-2026.05_a", "Conferência da fatura de maio");
      using (var response = await ana.Send(HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Padaria", 10m, Day, account.Id)))
         Assert.Equal("fatura-2026.05_a", response.Headers.GetValues("X-Operation-Id").Single());
      var market = await ana.Expense(account.Id, 20m, Day, "Mercado");
      await ana.Call(HttpMethod.Post, $"entries/{market.Id}/pay");
      ana.Operation(null);
      await ana.Expense(account.Id, 30m, Day, "Fora da rodada");

      var round = await ana.Get<Paged<AuditDto>>("workspace/audit?operationId=fatura-2026.05_a");
      Assert.Equal(["entry.pay", "entry.create", "entry.create"], round.Items.Select(x => x.Action));
      Assert.All(round.Items, x => Assert.Equal(("Conferência da fatura de maio", 1, true, false), (x.OperationNote, x.Changes, x.Undoable, x.IsUndone)));

      var operations = await ana.Get<Paged<OperationDto>>("workspace/audit/operations");
      var grouped = operations.Items.Single(x => x.OperationId == "fatura-2026.05_a");
      Assert.Equal((3, 3, 3, "user", "Ana"), (grouped.Records, grouped.Changes, grouped.Undoable, grouped.Actor, grouped.ActorName));
      Assert.Equal([("entry.create", 2), ("entry.pay", 1)], grouped.Actions.Select(x => (x.Action, x.Count)));
      // A call without the header is a round of its own, with a generated id.
      Assert.Contains(operations.Items, x => x.Records == 1 && x.Actions.Single().Action == "entry.create" && x.OperationId.Length == 32);
      Assert.True(operations.Items[0].LastAt >= operations.Items[^1].LastAt);
   }

   [Fact]
   public async Task A_malformed_operation_header_is_refused()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");

      ana.Operation("com espaço");
      var problem = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Padaria", 10m, Day, account.Id));
      Assert.Contains("X-Operation-Id", problem.Errors!.Keys);

      ana.Operation("ok", new string('x', 201));
      problem = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Padaria", 10m, Day, account.Id));
      Assert.Contains("X-Operation-Note", problem.Errors!.Keys);
      ana.Operation(null);
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries")).Total);
   }

   [Fact]
   public async Task The_trail_is_filtered_by_who_what_and_when()
   {
      var ana = await api.RegisterAsync("Ana");
      var account = await ana.Account("Conta");
      var created = await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Agente", CanWrite: true));
      var agent = api.Anonymous();
      agent.UseToken(created.Secret);
      var byAgent = await agent.Expense(account.Id, 42m, Day, "Lançado pelo agente");
      var byAna = await ana.Expense(account.Id, 10m, Day, "Lançado pela Ana");
      await ana.Call(HttpMethod.Post, $"entries/{byAgent.Id}/pay");

      var tokens = await ana.Get<Paged<AuditDto>>("workspace/audit?actor=token");
      var record = Assert.Single(tokens.Items);
      Assert.Equal(("apiToken", "Agente", created.Token.Id, "entry.create"), (record.Actor, record.ActorName, record.TokenId, record.Action));
      Assert.Single((await ana.Get<Paged<AuditDto>>($"workspace/audit?tokenId={created.Token.Id}")).Items);
      Assert.Empty((await ana.Get<Paged<AuditDto>>("workspace/audit?tokenId=999999")).Items);

      var people = await ana.Get<Paged<AuditDto>>("workspace/audit?actor=person&entity=entry");
      Assert.Equal(["entry.pay", "entry.create"], people.Items.Select(x => x.Action));
      Assert.All(people.Items, x => Assert.Null(x.TokenId));

      // Everything that happened to one entry, whoever did it.
      var history = await ana.Get<Paged<AuditDto>>($"workspace/audit?entityId={byAgent.Id}");
      Assert.Equal(["entry.pay", "entry.create"], history.Items.Select(x => x.Action));
      Assert.DoesNotContain(history.Items, x => x.EntityId == byAna.Id.ToString());

      var today = DateOnly.FromDateTime(DateTime.Now);
      Assert.Equal(people.Total, (await ana.Get<Paged<AuditDto>>($"workspace/audit?actor=person&entity=entry&from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}")).Total);
      Assert.Equal(0, (await ana.Get<Paged<AuditDto>>($"workspace/audit?to={today.AddDays(-2):yyyy-MM-dd}")).Total);
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, "workspace/audit?actor=alguem");

      var detail = await ana.Get<AuditDetailDto>($"workspace/audit/{history.Items[0].Id}");
      var change = Assert.Single(detail.Changes);
      Assert.Equal(("entry", byAgent.Id, "updated"), (change.Entity, change.EntityId, change.Kind));
      Assert.False(change.Before!.Value.GetProperty("paid").GetBoolean());
      Assert.True(change.After!.Value.GetProperty("paid").GetBoolean());
   }

   [Fact]
   public async Task Undoing_puts_entries_and_balances_back()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Feira");
      var kept = await ana.Expense(account.Id, 100m, Day, "Feira", category.Id, paid: true);

      // created → removed
      var extra = await ana.Expense(account.Id, 40m, Day, "Engano", paid: true);
      Assert.Equal(-140m, (await ana.AccountState(account.Id)).Balance);
      var undo = await Undo(ana, await Last(ana, "entry.create"));
      Assert.Equal((1, 0, "undone", "removed"), (undo.Undone, undo.Conflicts, undo.Items[0].Outcome, undo.Items[0].Effect));
      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/{extra.Id}");
      Assert.Equal(-100m, (await ana.AccountState(account.Id)).Balance);

      // updated → previous values, category and pattern included
      var other = await ana.Category("Outros");
      await ana.Put<EntryDto>($"entries/{kept.Id}", new EntryInput(EntryType.Expense, "Feira cara", 180m, Day.AddDays(3), account.Id, other.Id, Paid: true));
      Assert.Equal(-180m, (await ana.AccountState(account.Id)).Balance);
      await Undo(ana, await Last(ana, "entry.update"));
      var back = await ana.Get<EntryDto>($"entries/{kept.Id}");
      Assert.Equal(("Feira", 100m, Day, category.Id, true), (back.Text, back.Value, back.DueDate, back.CategoryId, back.Paid));
      Assert.Equal(-100m, (await ana.AccountState(account.Id)).Balance);

      // paid → pending again
      await ana.Call(HttpMethod.Post, $"entries/{kept.Id}/unpay");
      Assert.Equal((0m, -100m), ((await ana.AccountState(account.Id)).Balance, (await ana.AccountState(account.Id)).Pending));
      await Undo(ana, await Last(ana, "entry.unpay"));
      Assert.Equal((-100m, 0m), ((await ana.AccountState(account.Id)).Balance, (await ana.AccountState(account.Id)).Pending));

      // removed → restored, under a new id
      await ana.Call(HttpMethod.Delete, $"entries/{kept.Id}");
      Assert.Equal(0m, (await ana.AccountState(account.Id)).Balance);
      var deletion = await Last(ana, "entry.delete");
      undo = await Undo(ana, deletion);
      Assert.Equal("restored", undo.Items[0].Effect);
      var restored = Assert.Single((await ana.Get<EntrySearchResult>("entries?text=Feira")).Items);
      Assert.NotEqual(kept.Id, restored.Id);
      Assert.Equal((100m, Day, category.Id, true), (restored.Value, restored.DueDate, restored.CategoryId, restored.Paid));
      Assert.Equal(-100m, (await ana.AccountState(account.Id)).Balance);
      var detail = await ana.Get<AuditDetailDto>($"workspace/audit/{deletion.Id}");
      Assert.Equal((true, restored.Id), (detail.Changes[0].Undone, detail.Changes[0].RestoredAs));
      Assert.True(detail.Record.IsUndone);
      Assert.False(detail.Record.Undoable);

      // The undo is itself in the trail, and what was undone cannot be undone twice.
      var trail = await ana.Get<Paged<AuditDto>>("workspace/audit?entity=audit");
      Assert.Equal(4, trail.Total);
      Assert.Equal(undo.OperationId, trail.Items[0].OperationId);
      Assert.Equal(trail.Items[0].OperationId, detail.Record.UndoneByOperationId);
      var again = await Undo(ana, deletion);
      Assert.Equal((0, 1), (again.Undone, again.AlreadyUndone));
   }

   [Fact]
   public async Task A_whole_round_is_undone_at_once_newest_change_first()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var before = await ana.Expense(account.Id, 50m, Day, "Já existia", paid: true);

      ana.Operation("rodada-1");
      var created = await ana.Expense(account.Id, 10m, Day, "Criado na rodada");
      await ana.Put<EntryDto>($"entries/{created.Id}", new EntryInput(EntryType.Expense, "Criado e editado", 15m, Day, account.Id, Paid: true));
      await ana.Put<EntryDto>($"entries/{before.Id}", new EntryInput(EntryType.Expense, "Já existia", 70m, Day, account.Id, Paid: true));
      var doomed = await ana.Expense(account.Id, 5m, Day, "Criado e apagado");
      await ana.Call(HttpMethod.Delete, $"entries/{doomed.Id}");
      ana.Operation(null);
      Assert.Equal(-85m, (await ana.AccountState(account.Id)).Balance);

      var preview = await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest(OperationId: "rodada-1", DryRun: true));
      Assert.Equal((true, 5, 5, 5, 0), (preview.DryRun, preview.Records, preview.Changes, preview.Undone, preview.Conflicts));
      Assert.Equal(-85m, (await ana.AccountState(account.Id)).Balance);
      Assert.Equal(5, (await ana.Get<Paged<OperationDto>>("workspace/audit/operations")).Items.Single(x => x.OperationId == "rodada-1").Undoable);

      var undo = await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest(OperationId: "rodada-1"));
      Assert.Equal((false, 5, 0), (undo.DryRun, undo.Undone, undo.Conflicts));
      var left = Assert.Single((await ana.Get<EntrySearchResult>("entries")).Items);
      Assert.Equal((before.Id, 50m), (left.Id, left.Value));
      Assert.Equal(-50m, (await ana.AccountState(account.Id)).Balance);
      Assert.Equal(0, (await ana.Get<Paged<OperationDto>>("workspace/audit/operations")).Items.Single(x => x.OperationId == "rodada-1").Undoable);
   }

   [Fact]
   public async Task What_was_changed_again_later_is_a_conflict_and_stays_untouched()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var entry = await ana.Expense(account.Id, 100m, Day, "Aluguel");
      var creation = await Last(ana, "entry.create");
      var untouched = await ana.Expense(account.Id, 7m, Day, "Café");
      var second = await Last(ana, "entry.create");
      await ana.Put<EntryDto>($"entries/{entry.Id}", new EntryInput(EntryType.Expense, "Aluguel reajustado", 120m, Day, account.Id));
      var edit = await Last(ana, "entry.update");

      var undo = await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest([creation.Id, second.Id]));
      Assert.Equal((1, 1), (undo.Undone, undo.Conflicts));
      var conflict = undo.Items.Single(x => x.Outcome == "conflict");
      Assert.Equal((creation.Id, "entry", entry.Id), (conflict.AuditId, conflict.Entity, conflict.EntityId));
      Assert.False(string.IsNullOrEmpty(conflict.Reason));
      Assert.Equal(120m, (await ana.Get<EntryDto>($"entries/{entry.Id}")).Value);
      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/{untouched.Id}");
      Assert.True((await ana.Get<AuditDetailDto>($"workspace/audit/{creation.Id}")).Record.Undoable);

      // Selecting the later change as well makes it possible.
      undo = await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest([creation.Id, edit.Id]));
      Assert.Equal((2, 0), (undo.Undone, undo.Conflicts));
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries")).Total);
      Assert.Equal(0m, (await ana.AccountState(account.Id)).Pending);
   }

   [Fact]
   public async Task A_transfer_is_undone_with_both_legs()
   {
      var ana = await api.RegisterAsync();
      var bank = await ana.Account("Banco");
      var savings = await ana.Account("Reserva");
      var transfer = await ana.Post<TransferDto>("transfers", new TransferInput(bank.Id, savings.Id, 300m, Day));
      Assert.Equal((-300m, 300m), ((await ana.AccountState(bank.Id)).Balance, (await ana.AccountState(savings.Id)).Balance));

      await ana.Put<TransferDto>($"transfers/{transfer.Id}", new TransferInput(bank.Id, savings.Id, 450m, Day.AddDays(1)));
      await Undo(ana, await Last(ana, "transfer.update"));
      Assert.Equal((300m, Day), ((await ana.Get<TransferDto>($"transfers/{transfer.Id}")).Value, (await ana.Get<TransferDto>($"transfers/{transfer.Id}")).Date));

      await ana.Call(HttpMethod.Delete, $"transfers/{transfer.Id}");
      Assert.Equal(0m, (await ana.AccountState(savings.Id)).Balance);
      var undo = await Undo(ana, await Last(ana, "transfer.delete"));
      Assert.Equal(2, undo.Undone);
      var restored = await ana.Get<TransferDto>($"transfers/{transfer.Id}");
      Assert.Equal((bank.Id, savings.Id, 300m), (restored.FromAccountId, restored.ToAccountId, restored.Value));
      Assert.Equal((-300m, 300m), ((await ana.AccountState(bank.Id)).Balance, (await ana.AccountState(savings.Id)).Balance));

      undo = await Undo(ana, await Last(ana, "transfer.create"));
      Assert.Equal(2, undo.Undone);
      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"transfers/{transfer.Id}");
      Assert.Equal((0m, 0m), ((await ana.AccountState(bank.Id)).Balance, (await ana.AccountState(savings.Id)).Balance));
   }

   [Fact]
   public async Task A_series_goes_and_comes_back_whole()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Cartão", AccountType.CreditCard);
      var category = await ana.Category("Eletrônicos");
      await ana.Expense(account.Id, 900m, Day, "Notebook", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 3, SplitTotal: true));
      Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));

      var undo = await Undo(ana, await Last(ana, "entry.create"));
      Assert.Equal((4, 0), (undo.Undone, undo.Conflicts)); // three installments and the series
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries")).Total);
      Assert.Empty(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.Equal(0m, (await ana.AccountState(account.Id)).Pending);

      // Undoing the undo brings the purchase back, numbered as before.
      undo = await Undo(ana, await Last(ana, "audit.undo"));
      Assert.Equal((4, 0), (undo.Undone, undo.Conflicts));
      var installments = (await ana.Get<EntrySearchResult>("entries?sort=date")).Items;
      Assert.Equal([(300m, (short?)1, (short?)3), (300m, (short?)2, (short?)3), (300m, (short?)3, (short?)3)],
         installments.Select(x => (x.Value, x.RecurrenceItem, x.RecurrenceTotal)));
      Assert.Single(installments.Select(x => x.RecurrenceId).Distinct());
      Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.Equal(-900m, (await ana.AccountState(account.Id)).Pending);
   }

   [Fact]
   public async Task Ending_a_recurrence_can_be_reverted()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Assinaturas");
      var first = DateOnly.FromDateTime(DateTime.Today).AddDays(2);
      await ana.Expense(account.Id, 30m, first, "Streaming", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 0));
      var series = Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      var scheduled = (await ana.Get<EntrySearchResult>("entries")).Total;

      await ana.Call(HttpMethod.Post, $"recurrences/{series.Id}/end");
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries")).Total);

      var undo = await Undo(ana, await Last(ana, "recurrence.end"));
      Assert.Equal(0, undo.Conflicts);
      Assert.Equal(scheduled, (await ana.Get<EntrySearchResult>("entries")).Total);
      Assert.Single(await ana.Get<List<RecurrenceDto>>("recurrences"));
      Assert.Equal(-30m * scheduled, (await ana.AccountState(account.Id)).Pending);
   }

   [Fact]
   public async Task Bulk_changes_and_bulk_deletes_are_undone_in_one_go()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Farmácia");
      var ids = new List<long>();
      for (var i = 0; i < 4; i++) ids.Add((await ana.Expense(account.Id, 10m, Day.AddDays(i), $"Remédio {i}")).Id);

      await ana.Post<BulkResult>("entries/bulk-update", new { ids, changes = new BulkChanges { CategoryId = category.Id, Paid = true, ValueFactor = 2m } });
      Assert.Equal(-80m, (await ana.AccountState(account.Id)).Balance);
      var undo = await Undo(ana, await Last(ana, "entry.bulk-update"));
      Assert.Equal(4, undo.Undone);
      var state = await ana.AccountState(account.Id);
      Assert.Equal((0m, -40m), (state.Balance, state.Pending));
      Assert.All((await ana.Get<EntrySearchResult>("entries")).Items, x => Assert.True(!x.Paid && x.CategoryId is null && x.Value == 10m));

      await ana.Post<BulkResult>("entries/bulk-delete", new { ids });
      Assert.Equal(0, (await ana.Get<EntrySearchResult>("entries")).Total);
      undo = await Undo(ana, await Last(ana, "entry.bulk-delete"));
      Assert.Equal(4, undo.Undone);
      Assert.Equal(4, (await ana.Get<EntrySearchResult>("entries")).Total);
      Assert.Equal(-40m, (await ana.AccountState(account.Id)).Pending);
   }

   [Fact]
   public async Task A_budget_returns_to_what_it_was()
   {
      var ana = await api.RegisterAsync();
      var food = await ana.Category("Comida de rua");
      var month = DateOnly.FromDateTime(DateTime.Today);
      decimal Budget(BudgetDto budget) => budget.Lines.SingleOrDefault(x => x.CategoryId == food.Id)?.Budget ?? 0m;
      Task<BudgetDto> Read() => ana.Get<BudgetDto>($"budgets?year={month.Year}&month={month.Month}");

      await ana.Call(HttpMethod.Put, $"budgets/{food.Id}", new { value = 500m });
      var creation = await Last(ana, "budget.set");
      await ana.Call(HttpMethod.Put, $"budgets/{food.Id}", new { value = 650m });
      var change = await Last(ana, "budget.set");

      // The first one cannot go alone: the budget is no longer what it left.
      Assert.Equal((0, 1), ((await Undo(ana, creation)).Undone, (await Undo(ana, creation)).Conflicts));
      Assert.Equal(650m, Budget(await Read()));

      await Undo(ana, change);
      Assert.Equal(500m, Budget(await Read()));
      await Undo(ana, creation);
      Assert.Equal(0m, Budget(await Read()));
   }

   [Fact]
   public async Task An_import_is_undone_as_one_round()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta de origem");
      var category = await ana.Category("Importados");
      for (var i = 0; i < 3; i++) await ana.Expense(account.Id, 25m, Day.AddDays(i), $"Linha {i}", category.Id, paid: true);
      var file = await (await ana.Send(HttpMethod.Get, "entries/export")).Content.ReadAsStringAsync();

      var bruno = await api.RegisterAsync("Bruno");
      await bruno.Post<ImportResult>("import/entries", file);
      Assert.Equal(3, (await bruno.Get<EntrySearchResult>("entries")).Total);

      var record = await Last(bruno, "import.csv");
      Assert.Equal(3, record.Changes);
      var undo = await Undo(bruno, record);
      Assert.Equal((3, 0), (undo.Undone, undo.Conflicts));
      Assert.Equal(0, (await bruno.Get<EntrySearchResult>("entries")).Total);
      // Accounts and categories keep no previous state: the ones the file created stay, empty.
      var imported = (await bruno.Get<List<Application.Accounts.AccountDto>>("accounts")).Single(x => x.Text == "Conta de origem");
      Assert.Equal((0m, 0), (imported.Balance, imported.EntryCount));
   }

   [Fact]
   public async Task Only_an_owner_signed_in_as_a_person_undoes()
   {
      var ana = await api.RegisterAsync("Ana");
      var account = await ana.Account("Conta");
      var created = await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Agente", CanWrite: true));
      var agent = api.Anonymous();
      agent.UseToken(created.Secret);
      await agent.Expense(account.Id, 42m, Day, "Lançado pelo agente");
      var record = await Last(ana, "entry.create");

      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "workspace/audit/undo", new UndoRequest([record.Id]));
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Get, "workspace/audit/operations");
      await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "workspace/audit/undo", new UndoRequest());
      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Post, "workspace/audit/undo", new UndoRequest([long.MaxValue]));

      // Another workspace neither sees nor undoes it.
      var bruno = await api.RegisterAsync("Bruno");
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Post, "workspace/audit/undo", new UndoRequest([record.Id]));
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"workspace/audit/{record.Id}");

      // Records that keep no previous state are reported, not reverted.
      var accountRecord = await Last(ana, "account.create");
      var undo = await Undo(ana, accountRecord);
      Assert.Equal((0, 1, "notUndoable"), (undo.Undone, undo.NotUndoable, undo.Items.Single().Outcome));
      Assert.Equal(1, (await Undo(ana, record)).Undone);
   }

   private static async Task<AuditDto> Last(ApiSession session, string action) =>
      (await session.Get<Paged<AuditDto>>("workspace/audit?pageSize=200")).Items.First(x => x.Action == action);

   [Fact]
   public async Task Past_the_retention_a_record_stays_in_the_trail_but_can_no_longer_be_undone()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var rent = await ana.Expense(account.Id, 100m, Day, "Aluguel");
      var old = await Last(ana, "entry.create");
      var coffee = await ana.Expense(account.Id, 7m, Day, "Café");
      var recent = await Last(ana, "entry.create");
      await api.ExecuteAsync("UPDATE AuditLog SET At = DATEADD(month, -13, At) WHERE AuditLogID = @id", new SqlParameter("@id", old.Id));

      // The age alone decides, before anything is removed: the record is listed with what it did, without an undo.
      var listed = (await ana.Get<Paged<AuditDto>>("workspace/audit?pageSize=200")).Items;
      Assert.Equal((1, false), (listed.Single(x => x.Id == old.Id).Changes, listed.Single(x => x.Id == old.Id).Undoable));
      Assert.True(listed.Single(x => x.Id == recent.Id).Undoable);
      var undoable = (await ana.Get<Paged<AuditDto>>("workspace/audit?undoable=true&pageSize=200")).Items;
      Assert.Equal([recent.Id], undoable.Where(x => x.Action == "entry.create").Select(x => x.Id));
      var rounds = (await ana.Get<Paged<OperationDto>>("workspace/audit/operations?pageSize=200")).Items;
      Assert.Equal((1, 0), (rounds.Single(x => x.OperationId == old.OperationId).Changes, rounds.Single(x => x.OperationId == old.OperationId).Undoable));

      var undo = await ana.Post<UndoResult>("workspace/audit/undo", new UndoRequest([old.Id, recent.Id]));
      Assert.Equal((1, 0, 1), (undo.Undone, undo.Conflicts, undo.NotUndoable));
      Assert.False(string.IsNullOrEmpty(undo.Items.Single(x => x.AuditId == old.Id).Reason));
      Assert.Equal(100m, (await ana.Get<EntryDto>($"entries/{rent.Id}")).Value);
      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/{coffee.Id}");

      // The daily routine lets go of the before and after of what is past the retention, and of nothing else.
      await using (var scope = api.Services.CreateAsyncScope())
         await scope.ServiceProvider.GetRequiredService<AuditRetention>().LetGoAsync(scope.ServiceProvider.GetRequiredService<IAppDbContext>());
      const string kept = "SELECT COUNT(*) FROM AuditChanges WHERE AuditLogID = @id";
      Assert.Equal(0, await api.QueryScalarAsync<int>(kept, new SqlParameter("@id", old.Id)));
      Assert.Equal(1, await api.QueryScalarAsync<int>(kept, new SqlParameter("@id", recent.Id)));
      var detail = await ana.Get<AuditDetailDto>($"workspace/audit/{old.Id}");
      Assert.Equal((1, 0, false, false), (detail.Record.Changes, detail.Changes.Count, detail.Truncated, detail.Record.Undoable));
   }

   private static Task<UndoResult> Undo(ApiSession session, AuditDto record) =>
      session.Post<UndoResult>("workspace/audit/undo", new UndoRequest([record.Id]));
}
