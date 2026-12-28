using System.Globalization;
using System.Text;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Import;
using CashFlow.Application.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// Exports the matching entries as CSV, in the same layout the import reads,
/// so a workspace can be backed up and restored (or moved) through files.
/// </summary>
public sealed record ExportEntriesQuery(EntryFilter Filter) : IQuery<string>;

internal sealed class ExportEntriesHandler(EntryFilterBuilder filters, Lookups lookups) : IRequestHandler<ExportEntriesQuery, string>
{
   private const int MaxRows = 200_000;

   public async Task<string> Handle(ExportEntriesQuery request, CancellationToken ct)
   {
      var query = await filters.ApplyAsync(request.Filter, ct);
      var entries = await query.OrderBy(x => x.SearchDate).ThenBy(x => x.EntryID).Take(MaxRows).ToListAsync(ct);
      var accounts = await lookups.AccountsAsync(ct);
      var categories = await lookups.CategoriesAsync(ct);

      var csv = new StringBuilder();
      csv.AppendLine(string.Join(',', CsvLayout.Columns));
      foreach (var entry in entries)
      {
         var account = entry.AccountID.HasValue ? accounts.GetValueOrDefault(entry.AccountID.Value) : null;
         var category = entry.CategoryID.HasValue ? categories.GetValueOrDefault(entry.CategoryID.Value) : null;
         csv.AppendJoin(',',
            Csv.Escape(category?.HierarchyText),
            Csv.Escape(entry.Text),
            entry.DueDate.ToString(CsvLayout.DateFormat, CultureInfo.InvariantCulture),
            entry.SignedValue.ToString("0.00", CultureInfo.InvariantCulture),
            entry.Paid ? "1" : "0",
            Csv.Escape(account?.Text),
            Csv.Escape(account?.Type.ToString()),
            Csv.Escape(account?.DueDay?.ToString()),
            account is null ? CsvLayout.Null : account.Active ? "1" : "0",
            Csv.Escape(entry.RecurrencyID?.ToString()),
            Csv.Escape(entry.RecurrencyItem?.ToString()),
            Csv.Escape(entry.RecurrencyTotal?.ToString()),
            Csv.Escape(entry.PatternID?.ToString()),
            Csv.Escape(entry.TransferID));
         csv.AppendLine();
      }
      return csv.ToString();
   }
}
