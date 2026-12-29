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
using CashFlow.Domain.Statements;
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
      return StatementParser.Result("assistant", lines, 0, [Loc.T("Lido por {0} em {1}. Confira as linhas antes de gravar.", info.Model, info.Host)]);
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
/// <param name="Action"><c>create</c>, <c>settle</c> (mark as paid), <c>update</c> or <c>ignore</c>.</param>
/// <param name="EntryId">The entry to settle or update.</param>
/// <param name="StatementText">The description as the statement words it; remembered so the next statement is recognised.</param>
/// <param name="CategoryId">Update: omitted keeps the category, 0 clears it.</param>
/// <param name="Date">Create: the due date; the due date of the invoice when omitted.</param>
public sealed record StatementDecision(
   string Action, long? EntryId = null, string? StatementText = null, EntryType? Type = null, string? Text = null,
   decimal? Value = null, long? CategoryId = null, DateOnly? Date = null)
{
   public const string Create = "create";
   public const string Settle = "settle";
   public const string Update = "update";
   public const string Ignore = "ignore";
}

/// <param name="Value">The amount of the statement, when the entry has another.</param>
/// <param name="Text">A better description, learned from a previous statement.</param>
public sealed record MatchChangesDto(bool MarkPaid, decimal? Value = null, string? Text = null, long? CategoryId = null, string? CategoryText = null);

/// <param name="Confidence">From 0 to 1.</param>
/// <param name="Source"><c>alias</c> (learned from a previous statement), <c>pattern</c> (a similar description of the patterns book) or <c>none</c>.</param>
public sealed record EntryProposalDto(
   EntryType Type, string Text, decimal Value, DateOnly DueDate, long? CategoryId, string? CategoryText, decimal Confidence, string Source);

public sealed record MatchCandidateDto(EntryDto Entry, decimal Similarity);

/// <param name="Status"><c>matched</c>, <c>new</c>, <c>ambiguous</c> or <c>ignored</c>.</param>
/// <param name="Decision">The suggested decision, ready to be sent back to apply.</param>
public sealed record ReconciledLineDto(
   int Index, StatementLine Line, string Status, string? Reason, EntryDto? Entry, decimal? Similarity,
   MatchChangesDto? Changes, EntryProposalDto? Proposal, IReadOnlyList<MatchCandidateDto>? Candidates, StatementDecision Decision);

public sealed record ReconciliationSummaryDto(
   int Lines, int Matched, int New, int Ambiguous, int Ignored, decimal StatementTotal, decimal InvoiceTotal, decimal Difference);

/// <param name="DueDate">The date new entries get: the due date of the invoice; the last day of the month on other accounts.</param>
/// <param name="Missing">Entries of the period that the statement does not have.</param>
public sealed record ReconciliationDto(
   long AccountId, int Year, int Month, DateOnly DueDate, IReadOnlyList<ReconciledLineDto> Lines, IReadOnlyList<EntryDto> Missing,
   ReconciliationSummaryDto Summary);

/// <summary>Compares a statement with what is recorded for that invoice and proposes what to do with each line. Writes nothing.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ReconcileStatementQuery(long AccountId, int Year, int Month, IReadOnlyList<StatementLine> Lines) : IQuery<ReconciliationDto>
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

internal sealed class ReconcileStatementHandler(StatementPeriod periods, DescriptionMemory memory, EntryMapper mapper, Lookups lookups)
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
      var matches = StatementMatcher.Match(
         lines, [.. recorded.Select(x => new LedgerCandidate(x.EntryID, x.Kind, x.EntryValue, x.Text))],
         line => memory.AliasOf(StatementMatcher.TypeOf(line), line.Description)?.Text);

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

            case LineMatch.Ambiguous:
               reconciled.Add(new(match.Index, line, match.Status, null, null, null, null, null,
                  [.. match.Candidates!.OrderByDescending(x => x.Similarity).Select(x => new MatchCandidateDto(entries[x.EntryId], x.Similarity))],
                  new StatementDecision(StatementDecision.Ignore, StatementText: line.Description)));
               break;

            case LineMatch.Matched:
               var entry = entries[match.EntryId!.Value];
               var suggestion = memory.Suggest(type, line.Description);
               var better = suggestion.Source == DescriptionMemory.Alias && !string.Equals(suggestion.Text, entry.Text, StringComparison.OrdinalIgnoreCase) ? suggestion.Text : null;
               var category = entry.CategoryId is null && suggestion.CategoryId is not null ? suggestion.CategoryId : null;
               var changes = new MatchChangesDto(!entry.Paid, match.ValueDiffers ? value : null, better, category, NameOf(category));
               var action = changes.Value is not null || changes.Text is not null || changes.CategoryId is not null ? StatementDecision.Update
                  : changes.MarkPaid ? StatementDecision.Settle
                  : StatementDecision.Ignore;
               reconciled.Add(new(match.Index, line, match.Status, null, entry, match.Similarity, changes, null, null,
                  new StatementDecision(action, entry.Id, line.Description, Text: changes.Text, Value: changes.Value, CategoryId: changes.CategoryId)));
               break;

            default:
               var proposal = memory.Suggest(type, line.Description);
               reconciled.Add(new(match.Index, line, match.Status, null, null, null, null,
                  new EntryProposalDto(type, proposal.Text, value, dueDate, proposal.CategoryId, NameOf(proposal.CategoryId), proposal.Confidence, proposal.Source), null,
                  new StatementDecision(StatementDecision.Create, null, line.Description, type, proposal.Text, value, proposal.CategoryId, dueDate)));
               break;
         }
      }

      var taken = matches.Where(x => x.EntryId.HasValue).Select(x => x.EntryId!.Value)
         .Concat(matches.SelectMany(x => x.Candidates ?? []).Select(x => x.EntryId)).ToHashSet();
      var statementTotal = lines.Where(x => x.Kind != StatementLine.Payment).Sum(x => x.Amount);
      var invoiceTotal = -recorded.Sum(x => x.SignedValue);
      return new ReconciliationDto(
         account.AccountID, request.Year, request.Month, dueDate, reconciled,
         [.. recorded.Where(x => !taken.Contains(x.EntryID)).Select(x => entries[x.EntryID])],
         new ReconciliationSummaryDto(
            lines.Count, matches.Count(x => x.Status == LineMatch.Matched), matches.Count(x => x.Status == LineMatch.New),
            matches.Count(x => x.Status == LineMatch.Ambiguous), matches.Count(x => x.Status == LineMatch.Ignored),
            statementTotal, invoiceTotal, statementTotal - invoiceTotal));
   }

   private static string KindOf(StatementLine line) => line.Amount < 0 ? StatementLine.Refund : StatementLine.Purchase;
}

// ---------------------------------------------------------------------------------------------
// Apply: the decisions become entries, in one operation
// ---------------------------------------------------------------------------------------------

/// <param name="OperationId">The round this was recorded under; undoing it in the audit trail reverts everything applied here.</param>
/// <param name="Invoice">The invoice after applying; only for credit cards.</param>
public sealed record StatementApplyResult(string OperationId, int Created, int Settled, int Updated, int Ignored, InvoiceDto? Invoice);

/// <summary>
/// Applies what was decided for each line of a statement: record what is missing, confirm what is there,
/// fix what differs. One command, so the whole round is one audit record and can be undone as a whole.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ApplyStatementCommand(long AccountId, int Year, int Month, IReadOnlyList<StatementDecision> Decisions) : ICommand<StatementApplyResult>
{
   public const int MaxDecisions = 1000;
}

internal sealed class ApplyStatementValidator : IValidator<ApplyStatementCommand>
{
   private static readonly string[] Actions = [StatementDecision.Create, StatementDecision.Settle, StatementDecision.Update, StatementDecision.Ignore];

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
         else if (action is StatementDecision.Settle or StatementDecision.Update && decision.EntryId is not > 0)
            errors.Add(field + "entryId", "Lançamento não encontrado.");
      }
   }
}

internal sealed class ApplyStatementHandler(
   IAppDbContext db, ICurrentUser user, StatementPeriod periods, InvoiceReader invoices, DescriptionMemory memory, PatternBook patterns,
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

      int created = 0, settled = 0, updated = 0, ignored = 0;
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
               entry.Pay(due);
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
               if (!entry.Paid) entry.Pay(entry.DueDate);
               updated++;
               break;

            default:
               ignored++;
               break;
         }
         if (entry is { IsTransfer: false }) memory.Learn(entry.Kind, decision.StatementText, entry.Text, entry.CategoryID);
      }

      await db.SaveChangesAsync(ct);
      audit.Record("statement.apply", account.AccountID,
         Loc.T("{0}: {1} criados, {2} conferidos, {3} atualizados", $"{account.Text} {request.Month:00}/{request.Year}", created, settled, updated));

      var invoice = account.Kind == AccountType.CreditCard && account.DueDay is not null
         ? await invoices.DetailAsync(account, request.Year, request.Month, ct)
         : null;
      return new StatementApplyResult(operation.Id, created, settled, updated, ignored, invoice);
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

/// <summary>
/// What the workspace knows about descriptions: the aliases learned from previous statements and the
/// patterns book. Proposes a description and a category for a statement line, and learns from the answers.
/// </summary>
public sealed class DescriptionMemory(IAppDbContext db, ICurrentUser user)
{
   public const string Alias = "alias";
   public const string Pattern = "pattern";
   public const string None = "none";

   /// <summary>A pattern must look at least this much like the line to be proposed.</summary>
   private const decimal Recognisable = 0.5m;

   private Dictionary<(short Type, string Key), StatementAlias> _aliases = [];
   private List<(short Type, string Text, long CategoryId, int Uses, string[] Tokens)> _patterns = [];
   private bool _loaded;

   public sealed record Suggestion(string Text, long? CategoryId, decimal Confidence, string Source);

   public async Task LoadAsync(CancellationToken ct)
   {
      if (_loaded) return;
      _aliases = (await db.StatementAliases.ToListAsync(ct)).ToDictionary(x => (x.Type, x.Key));
      var categories = await db.Categories.Select(x => x.CategoryID).ToListAsync(ct);
      var live = categories.ToHashSet();
      _patterns = [.. (await db.Patterns.AsNoTracking().Select(x => new { x.Type, x.Text, x.CategoryID, x.Count }).ToListAsync(ct))
         .Where(x => live.Contains(x.CategoryID))
         .Select(x => (x.Type, x.Text, x.CategoryID, (int)x.Count, StatementText.Tokens(x.Text)))];
      _loaded = true;
   }

   public StatementAlias? AliasOf(EntryType type, string description) =>
      KeyOf(description) is { Length: > 0 } key ? _aliases.GetValueOrDefault(((short)type, key)) : null;

   private static string KeyOf(string? description) =>
      StatementText.Key(description) is { Length: > StatementAlias.KeyMaxLength } key ? key[..StatementAlias.KeyMaxLength] : StatementText.Key(description);

   public Suggestion Suggest(EntryType type, string description)
   {
      if (AliasOf(type, description) is { } alias) return new Suggestion(alias.Text, alias.CategoryID, 1m, Alias);

      var tokens = StatementText.Tokens(description);
      var best = _patterns.Where(x => x.Type == (short)type)
         .Select(x => (Pattern: x, Score: StatementText.Similarity(tokens, x.Tokens)))
         .Where(x => x.Score >= Recognisable)
         .OrderByDescending(x => x.Score).ThenByDescending(x => x.Pattern.Uses)
         .FirstOrDefault();
      return best.Pattern.Text is null
         ? new Suggestion(description.Trim(), null, 0m, None)
         : new Suggestion(best.Pattern.Text, best.Pattern.CategoryId, best.Score, Pattern);
   }

   /// <summary>Remembers how a statement description ended up recorded. The last answer wins.</summary>
   public void Learn(EntryType type, string? statementText, string text, long? categoryId)
   {
      var key = KeyOf(statementText);
      if (key.Length == 0) return;

      if (_aliases.TryGetValue(((short)type, key), out var alias)) alias.Confirm(text, categoryId);
      else
      {
         alias = StatementAlias.Learn(user.ResourceId, key, type, text, categoryId);
         db.StatementAliases.Add(alias);
         _aliases[((short)type, key)] = alias;
      }
   }
}
