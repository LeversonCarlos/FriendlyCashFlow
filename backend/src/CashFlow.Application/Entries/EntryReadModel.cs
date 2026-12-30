using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>Turns entries into what the API returns, resolving account and category names.</summary>
public sealed class EntryMapper(Lookups lookups, DateConvention dates)
{
   public async Task<List<EntryDto>> MapAsync(IEnumerable<Entry> entries, CancellationToken ct = default)
   {
      var list = entries as IReadOnlyCollection<Entry> ?? [.. entries];
      var accounts = await lookups.AccountsAsync(ct);
      var categories = await lookups.CategoriesAsync(ct);
      var open = await lookups.OpenSeriesAsync([.. list.Where(x => x.RecurrencyID.HasValue).Select(x => x.RecurrencyID!.Value).Distinct()], ct);
      var today = dates.Today;
      return [.. list.Select(entry => Map(entry, accounts, categories, open, today))];
   }

   public async Task<EntryDto> MapAsync(Entry entry, CancellationToken ct = default) => (await MapAsync([entry], ct))[0];

   private static EntryDto Map(Entry entry, Dictionary<long, Account> accounts, Dictionary<long, Category> categories, HashSet<long> open, DateOnly today)
   {
      // A series without an end is stored a few months ahead at a time: "3 of 12" would promise an end it does not have.
      var total = entry.RecurrencyID is { } series && open.Contains(series) ? null : entry.RecurrencyTotal;
      var due = DateConvention.ToDate(entry.DueDate);
      var account = entry.AccountID.HasValue ? accounts.GetValueOrDefault(entry.AccountID.Value) : null;
      var category = entry.CategoryID.HasValue ? categories.GetValueOrDefault(entry.CategoryID.Value) : null;
      return new EntryDto(
         entry.EntryID, entry.Kind, entry.Text,
         DateConvention.ToDate(entry.SearchDate), due, DateConvention.ToDate(entry.PayDate),
         entry.EntryValue, entry.SignedValue, entry.Paid, Overdue: !entry.Paid && due < today,
         entry.AccountID, account?.Text, account?.Active ?? true, entry.CategoryID, category?.HierarchyText,
         entry.RecurrencyID, entry.RecurrencyItem, total, entry.IsTransfer ? entry.TransferID : null);
   }
}

/// <summary>Applies an <see cref="EntryFilter"/> to the entries of the workspace. Every value is parameterised.</summary>
public sealed class EntryFilterBuilder(IAppDbContext db, Lookups lookups)
{
   private const int MaxTerms = 8;
   private const int MaxTexts = 200;

   public async Task<IQueryable<Entry>> ApplyAsync(EntryFilter filter, CancellationToken ct = default)
   {
      var query = db.Entries.AsNoTracking();

      foreach (var term in Terms(filter.Text))
         query = query.Where(x => x.Text.Contains(term));

      if (filter.Texts is { Length: > 0 })
      {
         var texts = filter.Texts.Where(x => !string.IsNullOrWhiteSpace(x)).Take(MaxTexts).ToArray();
         query = query.Where(x => texts.Contains(x.Text));
      }

      if (filter.AccountIds is { Length: > 0 })
      {
         var ids = filter.AccountIds.Take(500).Cast<long?>().ToArray();
         query = query.Where(x => ids.Contains(x.AccountID));
      }
      if (filter.CategoryIds is { Length: > 0 })
      {
         var categories = await lookups.CategoriesAsync(ct);
         var chosen = filter.CategoryIds.Where(id => id != EntryFilter.NoCategory).ToArray();
         var ids = CategoryTree.WithDescendants(categories.Values, chosen).Cast<long?>().ToArray();
         query = filter.CategoryIds.Contains(EntryFilter.NoCategory)
            ? query.Where(x => ids.Contains(x.CategoryID) || (x.CategoryID == null && (x.TransferID == null || x.TransferID == "")))
            : query.Where(x => ids.Contains(x.CategoryID));
      }
      if (filter.Type is EntryType.Expense or EntryType.Income)
      {
         var type = (short)filter.Type;
         query = query.Where(x => x.Type == type);
      }
      if (filter.Paid is { } paid) query = query.Where(x => x.Paid == paid);
      if (filter.From is { } from)
      {
         var start = from.ToDateTime(TimeOnly.MinValue);
         query = query.Where(x => x.SearchDate >= start);
      }
      if (filter.To is { } to)
      {
         var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
         query = query.Where(x => x.SearchDate < end);
      }
      if (filter.MinValue is { } min) query = query.Where(x => x.EntryValue >= min);
      if (filter.MaxValue is { } max) query = query.Where(x => x.EntryValue <= max);

      if (filter.Transfers == true) query = query.Where(x => x.TransferID != null && x.TransferID != "");
      if (filter.Transfers == false) query = query.WithoutTransfers();
      if (filter.Uncategorized == true) query = query.WithoutTransfers().Where(x => x.CategoryID == null);
      return query;
   }

   private static IEnumerable<string> Terms(string? text) =>
      (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(MaxTerms);
}

public static class EntryQueries
{
   /// <summary>Income and expense figures never count money that only moved between the user's own accounts.</summary>
   public static IQueryable<Entry> WithoutTransfers(this IQueryable<Entry> query) =>
      query.Where(x => x.TransferID == null || x.TransferID == "");

   /// <summary>Entries of the accounts in use: where something new may still be written.</summary>
   public static IQueryable<Entry> InUse(this IQueryable<Entry> query, IQueryable<Account> accounts) =>
      query.Where(x => accounts.Any(account => account.AccountID == x.AccountID && account.Active));

   /// <summary>
   /// Figures, charts and totals count the accounts in use, unless the reading asked for all of them.
   /// An account taken out of use keeps its entries on the lists, and only there.
   /// </summary>
   public static IQueryable<Entry> Counted(this IQueryable<Entry> query, CountedAccounts counted)
   {
      var accounts = counted.Query;
      return query.Where(x => accounts.Any(account => account.AccountID == x.AccountID));
   }

   public static IQueryable<Entry> Between(this IQueryable<Entry> query, DateTime start, DateTime end) =>
      query.Where(x => x.SearchDate >= start && x.SearchDate < end);
}
