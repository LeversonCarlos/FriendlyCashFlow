using System.Globalization;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Import;

/// <summary>
/// Loads entries from a CSV file in the <see cref="CsvLayout"/> format, creating the accounts, categories,
/// patterns and series it mentions. Everything is appended to the workspace, in one transaction.
/// </summary>
/// <param name="DryRun">Only reads and validates the file, reporting what would be created.</param>
[RequireRole(WorkspaceRole.Owner)]
public sealed record ImportEntriesCommand(TextReader Content, bool DryRun = false) : ICommand<ImportResult>;

public sealed record ImportResult(
   bool DryRun, int Rows, int Entries, int Accounts, int Categories, int Patterns, int Recurrences, int Transfers,
   DateOnly? From, DateOnly? To, int Skipped, IReadOnlyList<string> Warnings);

internal sealed class ImportEntriesHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit, DateConvention dates)
   : IRequestHandler<ImportEntriesCommand, ImportResult>
{
   private const int MaxRows = 500_000;
   private const int MaxWarnings = 50;
   private const int ChunkSize = 5000;

   public async Task<ImportResult> Handle(ImportEntriesCommand request, CancellationToken ct)
   {
      var warnings = new List<string>();
      var rows = Parse(request.Content, warnings, out var skipped);
      if (rows.Count == 0 && skipped == 0) throw Errors.Validation("file", "O arquivo não tem lançamentos.");

      var accounts = await ImportAccountsAsync(rows, request.DryRun, ct);
      var categories = await ImportCategoriesAsync(rows, request.DryRun, ct);
      var patterns = await ImportPatternsAsync(rows, categories.ByKey, request.DryRun, ct);
      var series = await ImportSeriesAsync(rows, accounts.ByName, categories.ByKey, patterns.ByKey, request.DryRun, ct);
      var transfers = rows.Where(x => x.TransferId is not null).Select(x => x.TransferId).Distinct().Count();

      if (!request.DryRun)
      {
         await InsertEntriesAsync(rows, accounts.ByName, categories.ByKey, patterns.ByKey, series.ByFileId, ct);
         audit.Record("import.csv", null, Loc.T("{0} lançamentos importados", rows.Count));
      }

      return new ImportResult(
         request.DryRun, rows.Count + skipped, rows.Count, accounts.Created, categories.Created, patterns.Created, series.Created, transfers,
         rows.Count > 0 ? rows.Min(x => x.DueDate) : null, rows.Count > 0 ? rows.Max(x => x.DueDate) : null, skipped, warnings);
   }

   // ---- reading -------------------------------------------------------------------------------

   private sealed record Row(
      string? CategoryPath, string Text, DateOnly DueDate, EntryType Type, decimal Value, bool Paid,
      string Account, AccountType AccountType, short? AccountDueDay, bool AccountActive,
      string? SeriesId, short? SeriesItem, short? SeriesTotal, string? PatternId, string? TransferId);

   private static List<Row> Parse(TextReader content, List<string> warnings, out int skipped)
   {
      skipped = 0;
      var rows = new List<Row>();
      using var lines = Csv.Read(content).GetEnumerator();
      if (!lines.MoveNext()) throw Errors.Validation("file", "O arquivo está vazio.");

      var header = lines.Current.Select(x => x.Trim().TrimStart('\uFEFF')).ToArray();
      var index = CsvLayout.Columns.ToDictionary(x => x, x => Array.FindIndex(header, h => h.Equals(x, StringComparison.OrdinalIgnoreCase)));
      var missing = index.Where(x => x.Value < 0).Select(x => x.Key).ToList();
      if (missing.Count > 0) throw Errors.Validation("file", "Colunas ausentes no arquivo: {0}.", string.Join(", ", missing));

      for (var line = 2; lines.MoveNext(); line++)
      {
         var fields = lines.Current;
         if (fields.Length == 1 && fields[0].Length == 0) continue;
         if (rows.Count >= MaxRows) throw Errors.Validation("file", "O arquivo excede o limite de {0} linhas.", MaxRows);

         string? Get(string column) => index[column] < fields.Length && fields[index[column]] is { Length: > 0 } value && value != CsvLayout.Null ? value : null;

         var problem = TryRead(Get, out var row);
         if (problem is null) rows.Add(row!);
         else
         {
            skipped++;
            if (warnings.Count < MaxWarnings) warnings.Add(Loc.T("Linha {0} ignorada: {1}", line, Loc.T(problem)));
         }
      }
      return rows;
   }

   private static string? TryRead(Func<string, string?> get, out Row? row)
   {
      row = null;
      var text = get("Description")?.Trim();
      if (string.IsNullOrEmpty(text)) return "descrição vazia.";
      if (!DateTime.TryParse(get("DueDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var due) || due.Year is < 1900 or > 2200) return "data inválida.";
      if (!decimal.TryParse(get("Value"), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value == 0) return "valor inválido.";
      var account = get("AccountsText")?.Trim();
      if (string.IsNullOrEmpty(account)) return "conta não informada.";

      var accountType = short.TryParse(get("AccountsType"), out var type) && Enum.IsDefined((AccountType)type) ? (AccountType)type : AccountType.General;
      row = new Row(
         get("CategoryText")?.Trim(), text.Length > Entry.TextMaxLength ? text[..Entry.TextMaxLength] : text,
         DateOnly.FromDateTime(due), value > 0 ? EntryType.Income : EntryType.Expense, Math.Abs(value), IsTrue(get("IsPaid")),
         account.Length > Account.TextMaxLength ? account[..Account.TextMaxLength] : account, accountType,
         short.TryParse(get("AccountsDueDay"), out var dueDay) && dueDay is >= 1 and <= 31 ? dueDay : null, IsTrue(get("AccountsActive") ?? "1"),
         get("RecurrencyID"), short.TryParse(get("RecurrencyItem"), out var item) ? item : null,
         short.TryParse(get("RecurrencyTotal"), out var total) ? total : null, get("PatternID"), get("TransferID"));
      return null;
   }

   private static bool IsTrue(string? value) => value is "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

   // ---- accounts ------------------------------------------------------------------------------

   private async Task<(Dictionary<string, Account> ByName, int Created)> ImportAccountsAsync(List<Row> rows, bool dryRun, CancellationToken ct)
   {
      var byName = (await db.Accounts.ToListAsync(ct)).GroupBy(x => x.Text, StringComparer.OrdinalIgnoreCase)
         .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
      var created = new List<Account>();
      foreach (var row in rows.GroupBy(x => x.Account, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()))
      {
         if (byName.ContainsKey(row.Account)) continue;
         // A card exported without its due day still needs one; the user can fix it later.
         var dueDay = row.AccountType == AccountType.CreditCard ? row.AccountDueDay ?? 10 : (short?)null;
         var account = Account.Open(user.ResourceId, row.Account, row.AccountType, row.AccountActive, dueDay: dueDay);
         byName[row.Account] = account;
         created.Add(account);
      }
      if (!dryRun && created.Count > 0)
      {
         db.Accounts.AddRange(created);
         await db.SaveChangesAsync(ct);
      }
      return (byName, created.Count);
   }

   // ---- categories ----------------------------------------------------------------------------

   private static string CategoryKey(EntryType type, string path) => $"{(short)type}|{path.ToUpperInvariant()}";

   /// <summary>Creates the missing categories level by level, because a child needs the id of its parent.</summary>
   private async Task<(Dictionary<string, Category> ByKey, int Created)> ImportCategoriesAsync(List<Row> rows, bool dryRun, CancellationToken ct)
   {
      var byKey = (await db.Categories.ToListAsync(ct)).GroupBy(x => CategoryKey(x.Kind, x.HierarchyText)).ToDictionary(g => g.Key, g => g.First());
      var paths = rows.Where(x => x.CategoryPath is not null && x.TransferId is null)
         .Select(x => (x.Type, Names: x.CategoryPath!.Split(Category.Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
         .Where(x => x.Names.Length > 0)
         .ToList();

      var created = 0;
      for (var level = 1; level <= (paths.Count == 0 ? 0 : paths.Max(x => x.Names.Length)); level++)
      {
         var pending = new List<(Category Category, Category? Parent)>();
         foreach (var (type, names) in paths.Where(x => x.Names.Length >= level))
         {
            var key = CategoryKey(type, string.Join(Category.Separator, names[..level]));
            if (byKey.ContainsKey(key)) continue;
            var parent = level == 1 ? null : byKey[CategoryKey(type, string.Join(Category.Separator, names[..(level - 1)]))];
            var category = Category.Create(user.ResourceId, type, names[level - 1], parent);
            byKey[key] = category;
            pending.Add((category, parent));
         }
         created += pending.Count;
         if (dryRun || pending.Count == 0) continue;

         db.Categories.AddRange(pending.Select(x => x.Category));
         await db.SaveChangesAsync(ct);
      }
      return (byKey, created);
   }

   // ---- patterns ------------------------------------------------------------------------------

   private static string PatternKey(EntryType type, long categoryId, string text) => $"{(short)type}|{categoryId}|{text.ToUpperInvariant()}";

   private static Category? CategoryOf(Row row, Dictionary<string, Category> categories) =>
      row.CategoryPath is null || row.TransferId is not null
         ? null
         : categories.GetValueOrDefault(CategoryKey(row.Type, string.Join(Category.Separator,
            row.CategoryPath.Split(Category.Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))));

   private async Task<(Dictionary<string, Pattern> ByKey, int Created)> ImportPatternsAsync(
      List<Row> rows, Dictionary<string, Category> categories, bool dryRun, CancellationToken ct)
   {
      if (dryRun)
      {
         var known = (await db.Patterns.AsNoTracking().Join(db.Categories, p => p.CategoryID, c => c.CategoryID, (p, c) => new { p.Type, c.HierarchyText, p.Text }).ToListAsync(ct))
            .Select(x => $"{x.Type}|{x.HierarchyText}|{x.Text}".ToUpperInvariant()).ToHashSet();
         var wanted = rows.Where(x => x.CategoryPath is not null && x.TransferId is null)
            .Select(x => $"{(short)x.Type}|{CategoryOf(x, categories)?.HierarchyText}|{x.Text}".ToUpperInvariant()).ToHashSet();
         return ([], wanted.Count(x => !known.Contains(x)));
      }

      var byKey = (await db.Patterns.ToListAsync(ct)).GroupBy(x => PatternKey((EntryType)x.Type, x.CategoryID, x.Text)).ToDictionary(g => g.Key, g => g.First());
      var created = new List<Pattern>();
      foreach (var row in rows)
      {
         if (CategoryOf(row, categories) is not { } category) continue;
         var key = PatternKey(row.Type, category.CategoryID, row.Text);
         if (byKey.ContainsKey(key)) continue;
         var pattern = Pattern.Remember(user.ResourceId, row.Type, category.CategoryID, row.Text);
         byKey[key] = pattern;
         created.Add(pattern);
      }
      foreach (var chunk in created.Chunk(ChunkSize))
      {
         db.Patterns.AddRange(chunk);
         await db.SaveChangesAsync(ct);
      }
      return (byKey, created.Count);
   }

   // ---- series --------------------------------------------------------------------------------

   /// <summary>The file only carries the id of each series, so its definition is rebuilt from the entries that share it.</summary>
   private async Task<(Dictionary<string, Recurrency> ByFileId, int Created)> ImportSeriesAsync(
      List<Row> rows, Dictionary<string, Account> accounts, Dictionary<string, Category> categories,
      Dictionary<string, Pattern> patterns, bool dryRun, CancellationToken ct)
   {
      var groups = rows.Where(x => x.SeriesId is not null && x.TransferId is null && x.CategoryPath is not null).GroupBy(x => x.SeriesId!).ToList();
      if (dryRun) return ([], groups.Count);

      var byFileId = new Dictionary<string, Recurrency>();
      foreach (var group in groups)
      {
         var ordered = group.OrderBy(x => x.DueDate).ToList();
         var last = ordered[^1];
         if (CategoryOf(last, categories) is not { } category) continue;
         if (!patterns.TryGetValue(PatternKey(last.Type, category.CategoryID, last.Text), out var pattern)) continue;

         var gaps = ordered.Zip(ordered.Skip(1), (a, b) => (double)(b.DueDate.DayNumber - a.DueDate.DayNumber)).Order().ToList();
         var frequency = gaps.Count == 0 ? RecurrenceType.Monthly : LedgerRules.InferFrequency(gaps[gaps.Count / 2]);
         var count = Math.Clamp(Math.Max(ordered.Count, last.SeriesTotal ?? 0), 2, Recurrency.MaxOccurrences);
         byFileId[group.Key] = Recurrency.Start(
            user.ResourceId, pattern.PatternID, accounts[last.Account].AccountID, last.Value, frequency, count,
            dates.ToStored(ordered[0].DueDate), dates.ToStored(last.DueDate));
      }
      db.Recurrencies.AddRange(byFileId.Values);
      await db.SaveChangesAsync(ct);
      return (byFileId, byFileId.Count);
   }

   // ---- entries -------------------------------------------------------------------------------

   private async Task InsertEntriesAsync(
      List<Row> rows, Dictionary<string, Account> accounts, Dictionary<string, Category> categories,
      Dictionary<string, Pattern> patterns, Dictionary<string, Recurrency> series, CancellationToken ct)
   {
      // Transfer ids are regenerated, so importing the same file twice never glues two transfers together.
      var transferIds = rows.Where(x => x.TransferId is not null).Select(x => x.TransferId!).Distinct()
         .ToDictionary(x => x, _ => Guid.NewGuid().ToString("N"));

      foreach (var chunk in rows.Chunk(ChunkSize))
      {
         foreach (var row in chunk)
         {
            var category = CategoryOf(row, categories);
            var pattern = category is null ? null : patterns.GetValueOrDefault(PatternKey(row.Type, category.CategoryID, row.Text));
            var recurrency = row.SeriesId is null ? null : series.GetValueOrDefault(row.SeriesId);
            db.Entries.Add(Entry.Restore(
               user.ResourceId, row.Type, row.Text, row.Value, dates.ToStored(row.DueDate), row.Paid || row.TransferId is not null,
               accounts[row.Account].AccountID, category?.CategoryID, pattern?.PatternID,
               recurrency?.RecurrencyID, recurrency is null ? null : row.SeriesItem, recurrency is null ? null : row.SeriesTotal,
               row.TransferId is null ? null : transferIds[row.TransferId]));
         }
         await db.SaveChangesAsync(ct);
      }
   }
}
