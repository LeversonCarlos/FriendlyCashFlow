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

/// <summary>Credit card invoices and the reconciliation of statements against the ledger.</summary>
internal static class StatementEndpoints
{
   // The file plus the multipart envelope.
   private const long MaxParseBytes = ParseStatementQuery.MaxFileBytes + 64 * 1024;

   public static void MapInvoices(this RouteGroupBuilder api)
   {
      var invoices = api.MapGroup("/accounts/{id:long}/invoices").WithTags("Credit card invoices");

      invoices.MapGet("", (long id, IDispatcher dispatcher, CancellationToken ct, int? year = null) =>
            dispatcher.Send(new ListInvoicesQuery(id, year), ct))
         .WithSummary("Invoices of a credit card in a year: total, paid and open amount of each month");

      invoices.MapGet("/{year:int}/{month:int}", (long id, int year, int month, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetInvoiceQuery(id, year, month), ct))
         .WithSummary("One invoice with its purchases and the payments made for it");

      invoices.MapPost("/{year:int}/{month:int}/pay", (long id, int year, int month, PayInvoiceRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new PayInvoiceCommand(id, year, month, body.FromAccountId, body.Amount, body.Date), ct))
         .WithSummary("Pay an invoice with money from another account")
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
         .WithDescription("Send JSON `{ text, year?, month? }` with the text copied from the statement, `multipart/form-data` with a `file` (CSV, OFX, TXT or PDF) and optional `year`/`month`, or the file itself as the body with `?year=&month=`. Nothing is stored. `assisted=true` (JSON property, form field or query string) hands the text to the language model of `GET /assistant` in place of the rules; it is refused when none is configured.");

      statements.MapPost("/reconcile", (ReconcileStatementRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ReconcileStatementQuery(body.AccountId, body.Year, body.Month, body.Lines, body.DueDate, body.Confirmed), ct))
         .WithSummary("Compare statement lines with the entries of an invoice and propose what to do with each one")
         .WithDescription("Nothing is written. Each line comes back as `matched`, `new`, `ambiguous`, `elsewhere` (of another card, named in `owner`) or `ignored`, with a suggested decision for `apply`. `doubt` comes when the statement does not seem to be the one of this invoice: ask the person, then send `confirmed: true`, or the account and month it gives. `dueDate` is the one `parse` read from the statement.");

      statements.MapPost("/apply", (ApplyStatementRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ApplyStatementCommand(body.AccountId, body.Year, body.Month, body.Decisions), ct))
         .WithSummary("Apply the decisions of a reconciliation in one operation")
         .WithDescription("Creates, confirms, fixes and removes entries. `ignore` with an `entryId` leaves the entry alone and still remembers what the description turned out to be. The answer carries the `operationId` to undo the whole round in the audit trail.");

      statements.MapGet("/rules", (string text, string? type, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetStatementRulesQuery(text, ApiV1.ParseEnum(type, EntryType.Expense, "type")), ct))
         .WithSummary("What a statement description means, by amount and day of the week")
         .WithDescription("`text` is the description as the statement words it. When nobody wrote rules for it, the answer is what follows from the statements already applied. The first rule that covers the amount and the day is the one used.");

      statements.MapPut("/rules", (StatementRulesRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new SaveStatementRulesCommand(body.Text, body.Type, body.Rules), ct))
         .WithSummary("Write the rules of a statement description, in place of the ones it has")
         .WithDescription("They are used from the next reconciliation on; nothing already recorded changes. Limits left out are no limit; days go from 0 (Sunday) to 6 (Saturday). Two rules cannot be for the same day and amount. An empty list forgets the description.");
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
         // The file itself as the body (text/csv, text/plain, application/pdf...), with the invoice in the query string.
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
