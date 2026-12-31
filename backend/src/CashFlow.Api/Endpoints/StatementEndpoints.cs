using System.Globalization;
using System.Text.Json;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Invoices;
using CashFlow.Application.Statements;
using CashFlow.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CashFlow.Api.Endpoints;

public sealed record PayInvoiceRequest(long FromAccountId, decimal? Amount = null, DateOnly? Date = null);
public sealed record ParseStatementRequest(string? Text, int? Year = null, int? Month = null, bool Assisted = false);
public sealed record ReconcileStatementRequest(
   long AccountId, int Year, int Month, IReadOnlyList<StatementLine> Lines, DateOnly? DueDate = null, bool Confirmed = false);
public sealed record StatementRulesRequest(string Text, IReadOnlyList<StatementRuleDto> Rules, EntryType Type = EntryType.Expense);
public sealed record ApplyStatementRequest(long AccountId, int Year, int Month, IReadOnlyList<StatementDecision> Decisions);

internal static class StatementEndpoints
{
   private const long MaxParseBytes = ParseStatementQuery.MaxFileBytes + 64 * 1024;

   public static void MapInvoices(this RouteGroupBuilder api)
   {
      var invoices = api.MapGroup("/accounts/{id:long}/invoices").WithTags("Credit card invoices");

      invoices.MapGet("", (long id, IDispatcher dispatcher, CancellationToken ct, int? year = null) =>
            dispatcher.Send(new ListInvoicesQuery(id, year), ct))
         .WithSummary("Invoices of a credit card in a year: total, paid and open amount of each month");

      invoices.MapGet("/{year:int}/{month:int}", (long id, int year, int month, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetInvoiceQuery(id, year, month), ct))
         .WithSummary("One invoice with its purchases and payments");

      invoices.MapPost("/{year:int}/{month:int}/pay", (long id, int year, int month, PayInvoiceRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new PayInvoiceCommand(id, year, month, body.FromAccountId, body.Amount, body.Date), ct))
         .WithSummary("Pay an invoice from another account")
         .WithDescription("Records a transfer into the card. `amount` defaults to the open amount; `date` must fall in the cycle of the invoice.");
   }

   public static void MapStatements(this RouteGroupBuilder api)
   {
      var statements = api.MapGroup("/statements").WithTags("Statements");

      statements.MapPost("/parse", async (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
            await dispatcher.Send(await ReadAsync(request, ct), ct))
         .Accepts<ParseStatementRequest>("application/json", "multipart/form-data", "text/plain", "text/csv", "application/pdf", "application/x-ofx", "application/octet-stream")
         .Produces<ParsedStatement>()
         .WithMetadata(new RequestSizeLimitAttribute(MaxParseBytes))
         .WithSummary("Read a bank or card statement into lines")
         .WithDescription("Send JSON `{ text, year?, month? }`, `multipart/form-data` with a `file` (CSV, OFX, TXT or PDF) and optional `year`/`month`, or the file as the body with `?year=&month=`. Nothing is stored. `assisted=true` (JSON property, form field or query string) sends the text to the language model of `GET /assistant` instead of using the rules, and is refused when none is configured.");

      statements.MapPost("/reconcile", (ReconcileStatementRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ReconcileStatementQuery(body.AccountId, body.Year, body.Month, body.Lines, body.DueDate, body.Confirmed), ct))
         .WithSummary("Compare statement lines with the entries of an invoice")
         .WithDescription("Nothing is written. Each line returns `matched`, `new`, `ambiguous`, `elsewhere` (of another card, in `owner`) or `ignored`, with a suggested decision for `apply`. `doubt` means that the statement may belong to another invoice: ask the user, then send `confirmed: true` or the suggested account and month. `dueDate` is the one returned by `parse`.");

      statements.MapPost("/apply", (ApplyStatementRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ApplyStatementCommand(body.AccountId, body.Year, body.Month, body.Decisions), ct))
         .WithSummary("Apply the decisions of a reconciliation in one operation")
         .WithDescription("Creates, settles, updates and removes entries. `ignore` with an `entryId` keeps the entry and learns the match. The response has the `operationId` used to undo it in the audit log.");

      statements.MapGet("/rules", (string text, string? type, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetStatementRulesQuery(text, ApiV1.ParseEnum(type, EntryType.Expense, "type")), ct))
         .WithSummary("Rules of a statement description, by amount and day of the week")
         .WithDescription("`text` is the description as printed on the statement. Without written rules, returns the ones learned from applied statements. The first rule that matches the amount and the day is used.");

      statements.MapPut("/rules", (StatementRulesRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new SaveStatementRulesCommand(body.Text, body.Type, body.Rules), ct))
         .WithSummary("Replace the rules of a statement description")
         .WithDescription("Applied from the next reconciliation on; recorded entries do not change. Omitted limits mean no limit, and days go from 0 (Sunday) to 6 (Saturday). Rules cannot overlap. An empty list deletes them.");
   }

   private static async Task<ParseStatementQuery> ReadAsync(HttpRequest request, CancellationToken ct)
   {
      if (request.HasJsonContentType())
      {
         try
         {
            var body = await request.ReadFromJsonAsync<ParseStatementRequest>(ct) ?? throw Errors.Validation("text", "Envie o arquivo ou o texto do extrato.");
            return new ParseStatementQuery(body.Text, null, body.Year, body.Month, body.Assisted);
         }
         catch (JsonException)
         {
            throw Errors.Validation("text", "Envie o arquivo ou o texto do extrato.");
         }
      }
      if (!request.HasFormContentType)
      {
         using var raw = new MemoryStream();
         await request.Body.CopyToAsync(raw, ct);
         return new ParseStatementQuery(null, raw.ToArray(), Number(request.Query["year"]), Number(request.Query["month"]), Flag(request.Query["assisted"]));
      }

      var form = await request.ReadFormAsync(ct);
      byte[]? content = null;
      if (form.Files.Count > 0)
      {
         await using var stream = form.Files[0].OpenReadStream();
         using var buffer = new MemoryStream();
         await stream.CopyToAsync(buffer, ct);
         content = buffer.ToArray();
      }
      return new ParseStatementQuery(
         form["text"].ToString() is { Length: > 0 } text ? text : null, content, Number(form["year"]), Number(form["month"]), Flag(form["assisted"]));
   }

   private static bool Flag(string? value) => bool.TryParse(value, out var flag) && flag;

   private static int? Number(string? value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
