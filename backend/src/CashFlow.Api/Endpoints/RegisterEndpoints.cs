using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Budgets;
using CashFlow.Application.Categories;
using CashFlow.Application.Patterns;
using CashFlow.Application.Recurrences;
using CashFlow.Application.Transfers;
using CashFlow.Domain;

namespace CashFlow.Api.Endpoints;

public sealed record SetBudgetRequest(decimal? Value);
public sealed record ChangeRecurrenceRequest(
   int? Count = null, decimal? Value = null, long? CategoryId = null, long? AccountId = null, string? Text = null, DateOnly? DueDate = null);

/// <summary>The registers around the entries: accounts, categories, transfers, series and budgets.</summary>
internal static class RegisterEndpoints
{
   public static void MapAccounts(this RouteGroupBuilder api)
   {
      var accounts = api.MapGroup("/accounts").WithTags("Accounts");

      accounts.MapGet("", (IDispatcher dispatcher, CancellationToken ct, bool includeInactive = true) =>
            dispatcher.Send(new ListAccountsQuery(includeInactive), ct))
         .WithSummary("Accounts with their current balance");

      accounts.MapPost("", async (AccountInput body, IDispatcher dispatcher, CancellationToken ct) =>
         {
            var account = await dispatcher.Send(new CreateAccountCommand(body), ct);
            return Results.Created($"/api/v1/accounts/{account.Id}", account);
         })
         .Produces<AccountDto>(StatusCodes.Status201Created)
         .WithSummary("Create an account");

      accounts.MapPut("/{id:long}", (long id, AccountInput body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new UpdateAccountCommand(id, body), ct))
         .WithSummary("Change an account");

      accounts.MapDelete("/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new DeleteAccountCommand(id), ct))
         .WithSummary("Remove an account that has no entries");
   }

   public static void MapCategories(this RouteGroupBuilder api)
   {
      var categories = api.MapGroup("/categories").WithTags("Categories");

      categories.MapGet("", (IDispatcher dispatcher, CancellationToken ct, string? type = null) =>
            dispatcher.Send(new ListCategoriesQuery(ApiV1.ParseEnum<EntryType>(type, "type")), ct))
         .WithSummary("Category tree, flattened in path order; `type` is `expense` or `income`");

      categories.MapPost("", async (CategoryInput body, IDispatcher dispatcher, CancellationToken ct) =>
         {
            var category = await dispatcher.Send(new CreateCategoryCommand(body), ct);
            return Results.Created($"/api/v1/categories/{category.Id}", category);
         })
         .Produces<CategoryDto>(StatusCodes.Status201Created)
         .WithSummary("Create a category");

      categories.MapPut("/{id:long}", (long id, CategoryInput body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new UpdateCategoryCommand(id, body), ct))
         .WithSummary("Rename or move a category");

      categories.MapDelete("/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new DeleteCategoryCommand(id), ct))
         .WithSummary("Remove a category that has no entries or subcategories");

      api.MapGet("/patterns", (string type, IDispatcher dispatcher, CancellationToken ct, string? text = null, int limit = 10) =>
            dispatcher.Send(new SuggestPatternsQuery(ApiV1.ParseEnum(type, EntryType.Expense, "type"), text, limit), ct))
         .WithTags("Entries")
         .WithSummary("Descriptions already used, with their category, last account and the value they repeat")
         .WithDescription("Use it before creating an entry to reuse the category the workspace already gives to a description.");
   }

   public static void MapTransfers(this RouteGroupBuilder api)
   {
      var transfers = api.MapGroup("/transfers").WithTags("Transfers");

      transfers.MapGet("/{id}", (string id, IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new GetTransferQuery(id), ct))
         .WithSummary("A transfer between two accounts");

      transfers.MapPost("", async (TransferInput body, IDispatcher dispatcher, CancellationToken ct) =>
         {
            var transfer = await dispatcher.Send(new CreateTransferCommand(body), ct);
            return Results.Created($"/api/v1/transfers/{transfer.Id}", transfer);
         })
         .Produces<TransferDto>(StatusCodes.Status201Created)
         .WithSummary("Move money between two accounts");

      transfers.MapPut("/{id}", (string id, TransferInput body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new UpdateTransferCommand(id, body), ct))
         .WithSummary("Change a transfer");

      transfers.MapDelete("/{id}", (string id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new DeleteTransferCommand(id), ct))
         .WithSummary("Remove a transfer (both sides)");
   }

   public static void MapRecurrences(this RouteGroupBuilder api)
   {
      var recurrences = api.MapGroup("/recurrences").WithTags("Recurrences");

      recurrences.MapGet("", (IDispatcher dispatcher, CancellationToken ct, bool activeOnly = true) =>
            dispatcher.Send(new ListRecurrencesQuery(activeOnly), ct))
         .WithSummary("Installment plans and fixed bills");

      recurrences.MapGet("/ended", (IDispatcher dispatcher, CancellationToken ct, int skip = 0, int take = 20, string? text = null) =>
            dispatcher.Send(new ListEndedRecurrencesQuery(skip, take, text), ct))
         .WithSummary("Series that are over, the latest to end first, a page at a time");

      recurrences.MapGet("/suggestions", (IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new SuggestFixedBillsQuery(), ct))
         .WithSummary("Bills that come almost every month and are not a series without end")
         .WithDescription("A description seen in at least 10 of the last 12 months, about once a month, whose latest entry is not in an open-ended series.");

      recurrences.MapPost("/suggestions/{patternId:long}", (long patternId, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new MakeFixedBillCommand(patternId), ct))
         .WithSummary("Make a bill go on by itself, from its latest entry")
         .WithDescription("The series its latest entry belongs to loses its end; a bill typed month after month becomes a monthly series without end. Either way it is kept scheduled three months ahead, with the value of that latest entry.");

      recurrences.MapPut("/{id:long}", (long id, ChangeRecurrenceRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new ChangeRecurrenceCommand(id, body.Count, body.Value, body.CategoryId, body.AccountId, body.Text, body.DueDate), ct))
         .WithSummary("Review a series: how many occurrences it has, and the description, value, category, account and day of the open ones")
         .WithDescription("`count` is the total of occurrences, settled ones included; `0` makes the series open-ended, kept scheduled three months ahead. `text`, `value`, `categoryId` and `accountId` apply to the occurrences still open and to the ones to come; `dueDate` is the new day of the first one still open, and the ones after it follow. What is omitted stays as it is. Settled occurrences are never changed or removed.");

      recurrences.MapPost("/{id:long}/end", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new EndRecurrenceCommand(id), ct))
         .WithSummary("Stop a series: its pending future entries are removed");
   }

   public static void MapBudgets(this RouteGroupBuilder api)
   {
      var budgets = api.MapGroup("/budgets").WithTags("Budgets");

      budgets.MapGet("", (int year, int month, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetBudgetQuery(year, month), ct))
         .WithSummary("Monthly budget by category against what was spent");

      budgets.MapGet("/period", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetPeriodBudgetQuery(from, to), ct))
         .WithSummary("Budget by category over the whole months between two dates")
         .WithDescription("Each ceiling is a monthly one and counts once per month of the period; `months` says how many.");

      budgets.MapPut("/{categoryId:long}", (long categoryId, SetBudgetRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new SetBudgetCommand(categoryId, body.Value), ct))
         .WithSummary("Set (or, with no value, remove) the monthly budget of a category");
   }
}
