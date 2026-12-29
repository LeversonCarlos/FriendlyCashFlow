using System.Text;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Entries;
using CashFlow.Application.Import;
using CashFlow.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CashFlow.Api.Endpoints;

public sealed record CreateEntriesRequest(IReadOnlyList<EntryInput> Entries);
public sealed record PayEntryRequest(DateOnly? PayDate = null);
public sealed record BulkUpdateRequest(IReadOnlyList<long> Ids, BulkChanges Changes);
public sealed record BulkDeleteRequest(IReadOnlyList<long> Ids);

/// <summary>Filters of the entry search, as query string parameters.</summary>
public sealed class EntrySearchParameters
{
   /// <summary>Words that must all appear in the description.</summary>
   [FromQuery] public string? Text { get; init; }

   /// <summary>Whole descriptions to include, one parameter for each.</summary>
   [FromQuery] public string[]? Texts { get; init; }
   [FromQuery] public long[]? AccountIds { get; init; }

   /// <summary>Categories to include; their subcategories come along. <c>0</c> adds the entries without a category.</summary>
   [FromQuery] public long[]? CategoryIds { get; init; }

   /// <summary><c>expense</c> or <c>income</c>.</summary>
   [FromQuery] public string? Type { get; init; }
   [FromQuery] public bool? Paid { get; init; }
   [FromQuery] public DateOnly? From { get; init; }
   [FromQuery] public DateOnly? To { get; init; }
   [FromQuery] public decimal? MinValue { get; init; }
   [FromQuery] public decimal? MaxValue { get; init; }

   /// <summary>true: only transfers; false: hide transfers.</summary>
   [FromQuery] public bool? Transfers { get; init; }
   [FromQuery] public bool? Uncategorized { get; init; }

   public EntryFilter ToFilter() => new()
   {
      Text = Text, Texts = Texts, AccountIds = AccountIds, CategoryIds = CategoryIds, Type = ApiV1.ParseEnum<EntryType>(Type, "type"), Paid = Paid, From = From, To = To,
      MinValue = MinValue, MaxValue = MaxValue, Transfers = Transfers, Uncategorized = Uncategorized
   };
}

internal static class EntryEndpoints
{
   private const long MaxImportBytes = 64 * 1024 * 1024;

   public static void MapEntries(this RouteGroupBuilder api)
   {
      var entries = api.MapGroup("/entries").WithTags("Entries");

      entries.MapGet("/month", (int year, int month, IDispatcher dispatcher, CancellationToken ct, [FromQuery] long[]? accountIds = null, long? accountId = null) =>
            dispatcher.Send(new GetMonthFlowQuery(year, month, [.. accountIds ?? [], .. accountId is > 0 ? new[] { accountId.Value } : []]), ct))
         .WithSummary("Statement of a month, with the running balance after each entry")
         .WithDescription("`accountIds` may be repeated to look at some accounts together; without it, all active accounts. Balances are those of the selected accounts as a whole.");

      entries.MapGet("/period", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct, [FromQuery] long[]? accountIds = null) =>
            dispatcher.Send(new GetPeriodFlowQuery(from, to, accountIds ?? []), ct))
         .WithSummary("Statement of any period, with the running balance after each entry")
         .WithDescription("`from` and `to` are both included. `accountIds` works as in the statement of a month.");

      entries.MapGet("", ([AsParameters] EntrySearchParameters filter, IDispatcher dispatcher, CancellationToken ct, int page = 1, int pageSize = 100, string? sort = null) =>
            dispatcher.Send(new SearchEntriesQuery(filter.ToFilter(), page, pageSize, sort), ct))
         .WithSummary("Search entries across the whole history")
         .WithDescription("Paged. `sort` accepts `-date` (default), `date`, `value`, `-value`, `text` and `-text`. The totals consider every match, not only the page.");

      entries.MapGet("/facets", ([AsParameters] EntrySearchParameters filter, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetEntryFacetsQuery(filter.ToFilter()), ct))
         .WithSummary("How many of the matching entries each account, category and description has")
         .WithDescription("Takes the filters of the search. Each list is counted without its own filter (the accounts without `accountIds`, the categories without `categoryIds`, the descriptions without `texts`), so the answer says what choosing another one would bring. `texts` holds the 200 descriptions with the most entries.");

      entries.MapGet("/export", async ([AsParameters] EntrySearchParameters filter, IDispatcher dispatcher, CancellationToken ct) =>
         {
            var csv = await dispatcher.Send(new ExportEntriesQuery(filter.ToFilter()), ct);
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray(), "text/csv", "entries.csv");
         })
         .Produces<string>(contentType: "text/csv")
         .WithSummary("Export the matching entries as CSV, in the layout the import reads");

      entries.MapGet("/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new GetEntryQuery(id), ct))
         .WithSummary("One entry");

      entries.MapPost("", async (EntryInput body, IDispatcher dispatcher, CancellationToken ct) =>
         {
            var created = await dispatcher.Send(new CreateEntriesCommand([body]), ct);
            return Results.Created($"/api/v1/entries/{created[0].Id}", created[0]);
         })
         .Produces<EntryDto>(StatusCodes.Status201Created)
         .WithSummary("Record an expense or an income")
         .WithDescription("With `recurrence`, the following occurrences are scheduled too and the first one is returned.");

      entries.MapPost("/batch", (CreateEntriesRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new CreateEntriesCommand(body.Entries), ct))
         .WithSummary("Record up to 1000 entries at once, all or nothing");

      entries.MapPut("/{id:long}", (long id, EntryInput body, IDispatcher dispatcher, CancellationToken ct, string? scope = null) =>
            dispatcher.Send(new UpdateEntryCommand(id, body, ApiV1.ParseEnum(scope, SeriesScope.Single, "scope")), ct))
         .WithSummary("Change an entry; `scope=future` also changes the following pending entries of its series");

      entries.MapPost("/{id:long}/pay", (long id, IDispatcher dispatcher, CancellationToken ct, PayEntryRequest? body = null) =>
            dispatcher.Send(new SetEntryPaidCommand(id, true, body?.PayDate), ct))
         .WithSummary("Mark as paid / received");

      entries.MapPost("/{id:long}/unpay", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new SetEntryPaidCommand(id, false), ct))
         .WithSummary("Mark as pending again");

      entries.MapDelete("/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct, string? scope = null) =>
            dispatcher.NoContent(new DeleteEntryCommand(id, ApiV1.ParseEnum(scope, SeriesScope.Single, "scope")), ct))
         .WithSummary("Remove an entry; `scope=future` also removes the following pending entries of its series");

      entries.MapPost("/bulk-update", (BulkUpdateRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new BulkUpdateEntriesCommand(body.Ids, body.Changes), ct))
         .WithSummary("Apply the same change to up to 5000 entries, all or nothing")
         .WithDescription("Category, account, paid state, dates (fixed or shifted), description (whole or find/replace) and value (factor).");

      entries.MapPost("/bulk-delete", (BulkDeleteRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new BulkDeleteEntriesCommand(body.Ids), ct))
         .WithSummary("Remove up to 5000 entries, all or nothing");
   }

   public static void MapImport(this RouteGroupBuilder api)
   {
      api.MapPost("/import/entries", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct, bool dryRun = false) =>
         {
            // Read up front: the parser is synchronous and the server does not allow synchronous reads of the body.
            using var body = new StreamReader(request.Body, Encoding.UTF8);
            using var content = new StringReader(await body.ReadToEndAsync(ct));
            return await dispatcher.Send(new ImportEntriesCommand(content, dryRun), ct);
         })
         .WithTags("Import")
         .Accepts<string>("text/csv")
         .WithMetadata(new RequestSizeLimitAttribute(MaxImportBytes))
         .WithSummary("Import entries from a CSV file sent as the request body")
         .WithDescription($"Columns: `{string.Join(',', CsvLayout.Columns)}`. Use `dryRun=true` to validate the file and see what would be created.");
   }
}
