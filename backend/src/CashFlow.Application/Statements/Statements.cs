using System.Text;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Assistant;
using CashFlow.Application.Auditing;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Invoices;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Statements;

/// <summary>Takes the text out of a PDF, line by line. Implemented outside the application so the PDF library stays at the edge.</summary>
public interface IPdfTextReader
{
   /// <returns>Null when the file cannot be read as a PDF.</returns>
   string? Read(byte[] file);
}

// ---------------------------------------------------------------------------------------------
// Parse: a file or pasted text becomes lines
// ---------------------------------------------------------------------------------------------

/// <summary>Reads a statement (CSV, OFX, PDF, or text copied from one). Nothing is stored.</summary>
/// <param name="Year">Year of the invoice, for dates written without one.</param>
/// <param name="Assisted">
/// Hands the text to the language model of the workspace (or of the installation), in place of the rules.
/// Only on request: the text of the statement leaves the installation.
/// </param>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ParseStatementQuery(string? Text, byte[]? File, int? Year = null, int? Month = null, bool Assisted = false) : IQuery<ParsedStatement>
{
   public const int MaxTextLength = 2 * 1024 * 1024;
   public const int MaxFileBytes = 5 * 1024 * 1024;
}

internal sealed class ParseStatementHandler(
   IPdfTextReader pdf, AssistantDirectory assistants, StatementReader reader, IOptions<AssistantOptions> assistantOptions, DateConvention dates)
   : IRequestHandler<ParseStatementQuery, ParsedStatement>
{
   public async Task<ParsedStatement> Handle(ParseStatementQuery request, CancellationToken ct)
   {
      var today = dates.Today;
      var reference = request.Year is { } year && request.Month is { } month
         ? DateOnly.FromDateTime(DateConvention.Month(year, month).End.AddDays(-1))
         : today;

      string? format = null;
      var text = request.Text;
      if (request.File is { Length: > 0 } file)
      {
         if (file.Length > ParseStatementQuery.MaxFileBytes) throw Errors.Validation("file", "O arquivo é grande demais (máximo de {0} MB).", ParseStatementQuery.MaxFileBytes / 1024 / 1024);
         if (IsPdf(file))
         {
            text = pdf.Read(file) ?? throw Errors.Validation("file", "Não foi possível ler este PDF. Copie o texto da fatura e cole aqui.");
            format = "pdf";
         }
         else text = Decode(file);
      }
      if (string.IsNullOrWhiteSpace(text)) throw Errors.Validation("text", "Envie o arquivo ou o texto do extrato.");
      if (text.Length > ParseStatementQuery.MaxTextLength) throw Errors.Validation("text", "O arquivo é grande demais (máximo de {0} MB).", ParseStatementQuery.MaxTextLength / 1024 / 1024);

      return request.Assisted ? await AssistedAsync(text, reference, ct) : StatementParser.Parse(text, reference, format);
   }

   private async Task<ParsedStatement> AssistedAsync(string text, DateOnly reference, CancellationToken ct)
   {
      var (info, connection) = await assistants.CurrentAsync(ct);
      if (connection is null) throw Errors.Validation("assisted", "A leitura por inteligência artificial não está configurada.");
      var limit = assistantOptions.Value.MaxCharacters;
      if (text.Length > limit) throw Errors.Validation("text", "O extrato é longo demais para a leitura por inteligência artificial (máximo de {0} caracteres).", limit);

      IReadOnlyList<StatementLine> read;
      try
      {
         read = await reader.ReadAsync(connection, text, reference, ct);
      }
      catch (AssistantException)
      {
         throw Errors.Validation("assisted", "A leitura por inteligência artificial falhou. Tente de novo, ou cole o texto da fatura para a leitura comum.");
      }

      // The model says what each line is; the signs follow from that here, so the rest of the flow sees the shape the rules produce.
      var lines = read.Select(StatementParser.Shaped).ToList();
      return StatementParser.Result("assistant", lines, 0, [Loc.T("Lido por {0} em {1}. Confira as linhas antes de gravar.", info.Model, info.Host)], StatementParser.PrintedDueDate(text));
   }

   private static bool IsPdf(byte[] file) => file.Length > 4 && file[0] == '%' && file[1] == 'P' && file[2] == 'D' && file[3] == 'F';

   /// <summary>Banks still export in Latin-1; UTF-8 is tried first because it fails loudly when it is not UTF-8.</summary>
   private static string Decode(byte[] file)
   {
      try
      {
         return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(file);
      }
      catch (DecoderFallbackException)
      {
         return Encoding.Latin1.GetString(file);
      }
   }
}

// ---------------------------------------------------------------------------------------------
// Reconcile: lines against the ledger, as a proposal
// ---------------------------------------------------------------------------------------------

/// <summary>What to do with one line of the statement.</summary>
/// <param name="Action"><c>create</c>, <c>settle</c> (mark as paid), <c>update</c>, <c>remove</c> or <c>ignore</c>.</param>
/// <param name="EntryId">The entry to settle, update or remove. With <c>ignore</c>, the entry the line is, which is remembered and left as it is.</param>
/// <param name="StatementText">The description as the statement words it; remembered so the next statement is recognised.</param>
/// <param name="CategoryId">Update: omitted keeps the category, 0 clears it.</param>
/// <param name="Date">Create: the due date; the due date of the invoice when omitted.</param>
/// <param name="Paid">Create and update: whether the entry ends up paid. A line of a statement is, so that is what omitting it means.</param>
/// <param name="StatementDate">When the movement happened, by the statement: with the amount, what tells one use of the description from another.</param>
/// <param name="Card">The digits of the card, as the statement prints them; remembered so the next statement is known to be of this account.</param>
public sealed record StatementDecision(
   string Action, long? EntryId = null, string? StatementText = null, EntryType? Type = null, string? Text = null,
   decimal? Value = null, long? CategoryId = null, DateOnly? Date = null, bool? Paid = null, DateOnly? StatementDate = null, string? Card = null)
{
   public const string Create = "create";
   public const string Settle = "settle";
   public const string Update = "update";
   public const string Remove = "remove";
   public const string Ignore = "ignore";
}

/// <param name="Value">The amount of the statement, when the entry has another.</param>
/// <param name="Text">The description the entry should have, by the rules of this statement description.</param>
public sealed record MatchChangesDto(bool MarkPaid, decimal? Value = null, string? Text = null, long? CategoryId = null, string? CategoryText = null);

/// <param name="Confidence">From 0 to 1.</param>
/// <param name="Source">
/// <c>rule</c> (somebody wrote it), <c>alias</c> (learned from a previous statement), <c>pattern</c> (a similar description of
/// the patterns book) or <c>none</c>.
/// </param>
public sealed record EntryProposalDto(
   EntryType Type, string Text, decimal Value, DateOnly DueDate, long? CategoryId, string? CategoryText, decimal Confidence, string Source);

public sealed record MatchCandidateDto(EntryDto Entry, decimal Similarity);

/// <summary>An account other than the one asked for.</summary>
public sealed record StatementOwnerDto(long AccountId, string AccountText);

/// <param name="Status"><c>matched</c>, <c>new</c>, <c>ambiguous</c>, <c>elsewhere</c> (of another card) or <c>ignored</c>.</param>
/// <param name="Entry">The entry the line is. With <c>elsewhere</c>, the one of the other card, when it is recorded there.</param>
/// <param name="Decision">The suggested decision, ready to be sent back to apply.</param>
/// <param name="Owner">With <c>elsewhere</c>, the card the line is of.</param>
public sealed record ReconciledLineDto(
   int Index, StatementLine Line, string Status, string? Reason, EntryDto? Entry, decimal? Similarity,
   MatchChangesDto? Changes, EntryProposalDto? Proposal, IReadOnlyList<MatchCandidateDto>? Candidates, StatementDecision Decision,
   StatementOwnerDto? Owner = null);

/// <param name="StatementTotal">What the statement charges on this account: without the payments and the lines of other cards.</param>
public sealed record ReconciliationSummaryDto(
   int Lines, int Matched, int New, int Ambiguous, int Ignored, decimal StatementTotal, decimal InvoiceTotal, decimal Difference, int Elsewhere = 0);

/// <summary>Why the statement may not be the one of the invoice it was sent for. To be asked about before anything is applied.</summary>
/// <param name="Reason">
/// <c>otherInvoice</c>: it seems to be the invoice of the account and month given here. <c>fewFound</c>: it has less than half
/// of what the invoice has recorded, so it is another statement, or part of one.
/// </param>
/// <param name="Recorded">How many entries the invoice asked for has.</param>
/// <param name="Found">How many of them the statement has.</param>
public sealed record StatementDoubtDto(string Reason, long AccountId, string AccountText, int Year, int Month, int Recorded, int Found)
{
   public const string OtherInvoice = "otherInvoice";
   public const string FewFound = "fewFound";
}

/// <param name="DueDate">The date new entries get: the due date of the invoice; the last day of the month on other accounts.</param>
/// <param name="Missing">Entries of the period that the statement does not have.</param>
/// <param name="Doubt">Only when the statement does not seem to be the one of this invoice.</param>
public sealed record ReconciliationDto(
   long AccountId, int Year, int Month, DateOnly DueDate, IReadOnlyList<ReconciledLineDto> Lines, IReadOnlyList<EntryDto> Missing,
   ReconciliationSummaryDto Summary, StatementDoubtDto? Doubt = null);

/// <summary>Compares a statement with what is recorded for that invoice and proposes what to do with each line. Writes nothing.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ReconcileStatementQuery(
   long AccountId, int Year, int Month, IReadOnlyList<StatementLine> Lines, DateOnly? DueDate = null, bool Confirmed = false) : IQuery<ReconciliationDto>
{
   public const int MaxLines = 1000;
}

internal sealed class ReconcileStatementValidator : IValidator<ReconcileStatementQuery>
{
   public void Validate(ReconcileStatementQuery request, ValidationErrors errors)
   {
      if (request.Lines is not { Count: > 0 }) errors.Add("lines", "Envie ao menos uma linha do extrato.");
      else if (request.Lines.Count > ReconcileStatementQuery.MaxLines) errors.Add("lines", "Envie no máximo {0} linhas por vez.", ReconcileStatementQuery.MaxLines);
      else if (request.Lines.Any(x => x is null || string.IsNullOrWhiteSpace(x.Description) || x.Amount == 0)) errors.Add("lines", "Cada linha precisa de descrição e valor.");
   }
}

internal sealed class ReconcileStatementHandler(
   IAppDbContext db, StatementPeriod periods, StatementCards cards, DescriptionMemory memory, EntryMapper mapper, Lookups lookups)
   : IRequestHandler<ReconcileStatementQuery, ReconciliationDto>
{
   public async Task<ReconciliationDto> Handle(ReconcileStatementQuery request, CancellationToken ct)
   {
      var (account, dueDate) = await periods.OfAsync(request.AccountId, request.Year, request.Month, ct);
      var recorded = await periods.EntriesOf(account, request.Year, request.Month).AsNoTracking().OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).ToListAsync(ct);
      var entries = (await mapper.MapAsync(recorded, ct)).ToDictionary(x => x.Id);
      var categories = await lookups.CategoriesAsync(ct);
      await memory.LoadAsync(ct);

      var lines = request.Lines.Select(x => x with { Kind = string.IsNullOrWhiteSpace(x.Kind) ? KindOf(x) : x.Kind.Trim().ToLowerInvariant() }).ToList();
      var reading = await cards.ReadAsync(account, request.Year, request.Month, lines, request.DueDate, request.Confirmed, ct);
      var matches = StatementMatcher.Match(
         lines, [.. recorded.Select(x => new LedgerCandidate(x.EntryID, x.Kind, x.EntryValue, x.Text))],
         memory.Likeness, reading.Elsewhere.ContainsKey);
      var elsewhere = await EntriesElsewhereAsync(matches, reading, ct);
      var accounts = await lookups.AccountsAsync(ct);

      string? NameOf(long? categoryId) => categoryId.HasValue ? categories.GetValueOrDefault(categoryId.Value)?.HierarchyText : null;

      var reconciled = new List<ReconciledLineDto>(lines.Count);
      foreach (var match in matches)
      {
         var line = lines[match.Index];
         var type = StatementMatcher.TypeOf(line);
         var value = Math.Abs(line.Amount);
         switch (match.Status)
         {
            case LineMatch.Ignored:
               reconciled.Add(new(match.Index, line, match.Status, "payment", null, null, null, null, null, new StatementDecision(StatementDecision.Ignore)));
               break;

            case LineMatch.Elsewhere:
               var owner = reading.Elsewhere[match.Index];
               reconciled.Add(new(match.Index, line, match.Status, null, owner.EntryId is { } there ? elsewhere.GetValueOrDefault(there) : null, null, null, null, null,
                  new StatementDecision(StatementDecision.Ignore, Card: line.Card), new StatementOwnerDto(owner.AccountId, accounts[owner.AccountId].Text)));
               break;

            case LineMatch.Ambiguous:
               reconciled.Add(new(match.Index, line, match.Status, null, null, null, null, null,
                  [.. match.Candidates!.OrderByDescending(x => x.Similarity).Select(x => new MatchCandidateDto(entries[x.EntryId], x.Similarity))],
                  new StatementDecision(StatementDecision.Ignore, StatementText: line.Description, StatementDate: line.Date, Card: line.Card)));
               break;

            case LineMatch.Matched:
               var entry = entries[match.EntryId!.Value];
               var better = memory.BetterFor(line, entry.Text, entry.Paid);
               // The description and the category of a rule go together; an entry that keeps its name only gets the category it lacks.
               var category = better?.CategoryId ?? (entry.CategoryId is null ? memory.CategoryOf(line, entry.Text) : null);
               if (category == entry.CategoryId) category = null;
               var changes = new MatchChangesDto(!entry.Paid, match.ValueDiffers ? value : null, better?.Text, category, NameOf(category));
               var action = changes.Value is not null || changes.Text is not null || changes.CategoryId is not null ? StatementDecision.Update
                  : changes.MarkPaid ? StatementDecision.Settle
                  : StatementDecision.Ignore;
               reconciled.Add(new(match.Index, line, match.Status, null, entry, match.Similarity, changes, null, null,
                  new StatementDecision(action, entry.Id, line.Description, Text: changes.Text, Value: changes.Value, CategoryId: changes.CategoryId, StatementDate: line.Date, Card: line.Card)));
               break;

            default:
               var proposal = memory.Suggest(line);
               reconciled.Add(new(match.Index, line, match.Status, null, null, null, null,
                  new EntryProposalDto(type, proposal.Text, value, dueDate, proposal.CategoryId, NameOf(proposal.CategoryId), proposal.Confidence, proposal.Source), null,
                  new StatementDecision(StatementDecision.Create, null, line.Description, type, proposal.Text, value, proposal.CategoryId, dueDate, StatementDate: line.Date, Card: line.Card)));
               break;
         }
      }

      var taken = matches.Where(x => x.EntryId.HasValue).Select(x => x.EntryId!.Value)
         .Concat(matches.SelectMany(x => x.Candidates ?? []).Select(x => x.EntryId)).ToHashSet();
      var statementTotal = matches.Where(x => x.Status is not (LineMatch.Ignored or LineMatch.Elsewhere)).Sum(x => lines[x.Index].Amount);
      var invoiceTotal = -recorded.Sum(x => x.SignedValue);
      var found = recorded.Count(x => taken.Contains(x.EntryID));
      StatementDoubtDto? doubt = null;
      if (reading.Other is { } other)
         doubt = new(StatementDoubtDto.OtherInvoice, other.Account.AccountID, other.Account.Text, other.Year, other.Month, recorded.Count, found);
      else if (!request.Confirmed && StatementOrigin.LeavesMostOut(recorded.Count, found))
         doubt = new(StatementDoubtDto.FewFound, account.AccountID, account.Text, request.Year, request.Month, recorded.Count, found);
      return new ReconciliationDto(
         account.AccountID, request.Year, request.Month, dueDate, reconciled,
         [.. recorded.Where(x => !taken.Contains(x.EntryID)).Select(x => entries[x.EntryID])],
         new ReconciliationSummaryDto(
            lines.Count, matches.Count(x => x.Status == LineMatch.Matched), matches.Count(x => x.Status == LineMatch.New),
            matches.Count(x => x.Status == LineMatch.Ambiguous), matches.Count(x => x.Status == LineMatch.Ignored),
            statementTotal, invoiceTotal, statementTotal - invoiceTotal, matches.Count(x => x.Status == LineMatch.Elsewhere)),
         doubt);
   }

   /// <summary>The entries of other cards that lines of this statement are.</summary>
   private async Task<Dictionary<long, EntryDto>> EntriesElsewhereAsync(IReadOnlyList<LineMatch> matches, StatementReading reading, CancellationToken ct)
   {
      var ids = matches.Where(x => x.Status == LineMatch.Elsewhere).Select(x => reading.Elsewhere[x.Index].EntryId).OfType<long>().ToList();
      if (ids.Count == 0) return [];
      return (await mapper.MapAsync(await db.Entries.AsNoTracking().Where(x => ids.Contains(x.EntryID)).ToListAsync(ct), ct)).ToDictionary(x => x.Id);
   }

   private static string KindOf(StatementLine line) => line.Amount < 0 ? StatementLine.Refund : StatementLine.Purchase;
}

// ---------------------------------------------------------------------------------------------
// Apply: the decisions become entries, in one operation
// ---------------------------------------------------------------------------------------------

/// <param name="OperationId">The round this was recorded under; undoing it in the audit trail reverts everything applied here.</param>
/// <param name="Invoice">The invoice after applying; only for credit cards.</param>
public sealed record StatementApplyResult(string OperationId, int Created, int Settled, int Updated, int Removed, int Ignored, InvoiceDto? Invoice);

/// <summary>
/// Applies what was decided for each line of a statement: record what is missing, confirm what is there,
/// fix what differs, remove what the statement does not have. One command, so the whole round is one audit record and can be undone as a whole.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ApplyStatementCommand(long AccountId, int Year, int Month, IReadOnlyList<StatementDecision> Decisions) : ICommand<StatementApplyResult>
{
   public const int MaxDecisions = 1000;
}

internal sealed class ApplyStatementValidator : IValidator<ApplyStatementCommand>
{
   private static readonly string[] Actions = [StatementDecision.Create, StatementDecision.Settle, StatementDecision.Update, StatementDecision.Remove, StatementDecision.Ignore];

   public void Validate(ApplyStatementCommand request, ValidationErrors errors)
   {
      if (request.Decisions is not { Count: > 0 })
      {
         errors.Add("decisions", "Envie ao menos uma decisão.");
         return;
      }
      if (request.Decisions.Count > ApplyStatementCommand.MaxDecisions) errors.Add("decisions", "Envie no máximo {0} decisões por vez.", ApplyStatementCommand.MaxDecisions);

      for (var i = 0; i < request.Decisions.Count && i < ApplyStatementCommand.MaxDecisions; i++)
      {
         var decision = request.Decisions[i];
         var field = $"decisions[{i}].";
         var action = decision?.Action?.Trim().ToLowerInvariant();
         if (decision is null || !Actions.Contains(action)) errors.Add(field + "action", "Valor inválido. Use um destes: {0}.", string.Join(", ", Actions));
         else if (action == StatementDecision.Create)
         {
            if (string.IsNullOrWhiteSpace(decision.Text)) errors.Add(field + "text", "Preencha este campo.");
            if (decision.Value is not > 0) errors.Add(field + "value", "Informe um valor diferente de zero.");
         }
         else if (action != StatementDecision.Ignore && decision.EntryId is not > 0)
            errors.Add(field + "entryId", "Lançamento não encontrado.");
      }
   }
}

internal sealed class ApplyStatementHandler(
   IAppDbContext db, ICurrentUser user, StatementPeriod periods, InvoiceReader invoices, StatementCards cards, DescriptionMemory memory, PatternBook patterns,
   AuditTrail audit, OperationContext operation, DateConvention dates)
   : IRequestHandler<ApplyStatementCommand, StatementApplyResult>
{
   public async Task<StatementApplyResult> Handle(ApplyStatementCommand request, CancellationToken ct)
   {
      var (account, dueDate) = await periods.OfAsync(request.AccountId, request.Year, request.Month, ct);
      var categories = await db.Categories.ToDictionaryAsync(x => x.CategoryID, ct);
      var ids = request.Decisions.Where(x => x.EntryId is > 0).Select(x => x.EntryId!.Value).Distinct().ToList();
      var entries = await db.Entries.Where(x => ids.Contains(x.EntryID) && x.AccountID == account.AccountID).ToDictionaryAsync(x => x.EntryID, ct);
      await memory.LoadAsync(ct);

      int created = 0, settled = 0, updated = 0, removed = 0, ignored = 0;
      var made = new List<(string? Ending, bool Here)>();
      for (var i = 0; i < request.Decisions.Count; i++)
      {
         var decision = request.Decisions[i];
         var field = $"decisions[{i}].";
         Entry? entry = null;
         switch (decision.Action.Trim().ToLowerInvariant())
         {
            case StatementDecision.Create:
               account.InUse("accountId");
               var type = decision.Type == EntryType.Income ? EntryType.Income : EntryType.Expense;
               var due = dates.ToStored(decision.Date ?? dueDate);
               entry = Entry.Create(user.ResourceId, type, decision.Text!, decision.Value!.Value, due, account.AccountID);
               var category = Category(decision.CategoryId, categories, field);
               entry.Describe(entry.Text, category, await patterns.ResolveAsync(type, category, entry.Text, ct));
               if (decision.Paid != false) entry.Pay(due);
               db.Entries.Add(entry);
               created++;
               break;

            case StatementDecision.Settle:
               entry = Existing(decision, entries, field);
               if (!entry.Paid) entry.Pay(entry.DueDate);
               settled++;
               break;

            case StatementDecision.Update:
               entry = Existing(decision, entries, field);
               if (entry.IsTransfer) throw Errors.Validation(field + "entryId", "Transferências não têm categoria nem descrição livre.");
               var text = string.IsNullOrWhiteSpace(decision.Text) ? entry.Text : decision.Text;
               var newCategory = decision.CategoryId is null
                  ? entry.CategoryID.HasValue ? categories.GetValueOrDefault(entry.CategoryID.Value) : null
                  : Category(decision.CategoryId, categories, field);
               if (decision.Value is > 0) entry.ChangeValue(decision.Value.Value);
               entry.Describe(text, newCategory, await patterns.ResolveAsync(entry.Kind, newCategory, text.Trim(), ct));
               if (decision.Paid == false) entry.Unpay();
               else if (!entry.Paid) entry.Pay(entry.DueDate);
               updated++;
               break;

            case StatementDecision.Remove:
               db.Entries.Remove(Existing(decision, entries, field));
               removed++;
               break;

            default:
               entry = entries.GetValueOrDefault(decision.EntryId ?? 0);
               ignored++;
               break;
         }
         made.Add((decision.Card, entry is not null));
         if (entry is { IsTransfer: false }) memory.Learn(entry.Kind, decision.StatementText, entry.Text, entry.CategoryID, decision.Value is > 0 ? decision.Value.Value : entry.EntryValue, decision.StatementDate);
      }

      await cards.LearnAsync(account.AccountID, made, ct);
      await db.SaveChangesAsync(ct);
      audit.Record("statement.apply", account.AccountID,
         Loc.T("{0}: {1} criados, {2} conferidos, {3} atualizados, {4} removidos", $"{account.Text} {request.Month:00}/{request.Year}", created, settled, updated, removed));

      var invoice = account.Kind == AccountType.CreditCard && account.DueDay is not null
         ? await invoices.DetailAsync(account, request.Year, request.Month, ct)
         : null;
      return new StatementApplyResult(operation.Id, created, settled, updated, removed, ignored, invoice);
   }

   private static Category? Category(long? id, Dictionary<long, Category> categories, string field) =>
      id is not > 0 ? null : categories.GetValueOrDefault(id.Value) ?? throw Errors.Validation(field + "categoryId", "Categoria não encontrada.");

   private static Entry Existing(StatementDecision decision, Dictionary<long, Entry> entries, string field) =>
      entries.GetValueOrDefault(decision.EntryId ?? 0) ?? throw Errors.Validation(field + "entryId", "Lançamento não encontrado.");
}

// ---------------------------------------------------------------------------------------------
// Shared pieces
// ---------------------------------------------------------------------------------------------

/// <summary>Which entries a statement of an account and month is compared with, and the date its new entries get.</summary>
public sealed class StatementPeriod(IAppDbContext db, InvoiceReader invoices)
{
   public async Task<(Account Account, DateOnly DueDate)> OfAsync(long accountId, int year, int month, CancellationToken ct)
   {
      var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.AccountID == accountId, ct)
         ?? throw Errors.Validation("accountId", "Conta não encontrada.");
      var (_, end) = DateConvention.Month(year, month);
      var dueDate = account.Kind == AccountType.CreditCard && account.DueDay is not null
         ? InvoiceReader.CycleOf(account, year, month).DueDate
         : DateOnly.FromDateTime(end.AddDays(-1));
      return (account, dueDate);
   }

   /// <summary>A card: what is due in that month. Any other account: what happened in that month.</summary>
   public IQueryable<Entry> EntriesOf(Account account, int year, int month)
   {
      if (account.Kind == AccountType.CreditCard) return invoices.EntriesOf(account.AccountID, year, month);
      var (start, end) = DateConvention.Month(year, month);
      return db.Entries.WithoutTransfers().Where(x => x.AccountID == account.AccountID).Between(start, end);
   }
}
