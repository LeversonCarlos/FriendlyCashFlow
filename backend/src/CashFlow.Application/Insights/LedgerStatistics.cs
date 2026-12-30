using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Entries;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Insights;

/// <summary>Income or expense of one category in one month, in the accounts the reading counts. Transfers are never part of it.</summary>
public readonly record struct MonthCategoryTotal(DateTime Month, EntryType Type, long? CategoryId, decimal Total, decimal Pending);

/// <summary>Accumulated position of an account: what was settled and what is still pending.</summary>
public readonly record struct AccountPosition(long AccountId, decimal Paid, decimal Total);

/// <summary>
/// The aggregated reads every dashboard and report is built from. Each one is a single grouped
/// query, so the cost does not grow with the years of history kept in the workspace.
/// </summary>
public sealed class LedgerStatistics(IAppDbContext db, CountedAccounts counted)
{
   public async Task<List<MonthCategoryTotal>> ByMonthAndCategoryAsync(DateTime start, DateTime end, CancellationToken ct = default)
   {
      var rows = await db.Entries
         .WithoutTransfers()
         .Counted(counted)
         .Between(start, end)
         .GroupBy(x => new { x.SearchDate.Year, x.SearchDate.Month, x.Type, x.CategoryID })
         .Select(g => new
         {
            g.Key.Year,
            g.Key.Month,
            g.Key.Type,
            g.Key.CategoryID,
            Total = g.Sum(x => x.EntryValue),
            Pending = g.Sum(x => x.Paid ? 0m : x.EntryValue)
         })
         .ToListAsync(ct);
      return [.. rows.Select(x => new MonthCategoryTotal(new DateTime(x.Year, x.Month, 1), (EntryType)x.Type, x.CategoryID, x.Total, x.Pending))];
   }

   /// <summary>Position of every account considering the months before <paramref name="before"/> (all of them when omitted).</summary>
   public async Task<Dictionary<long, AccountPosition>> PositionsAsync(DateTime? before = null, CancellationToken ct = default)
   {
      var rows = await db.Balances
         .Where(x => before == null || x.Date < before)
         .GroupBy(x => x.AccountID)
         .Select(g => new { AccountID = g.Key, Paid = g.Sum(x => x.PaidValue), Total = g.Sum(x => x.TotalValue) })
         .ToListAsync(ct);
      return rows.ToDictionary(x => x.AccountID, x => new AccountPosition(x.AccountID, x.Paid, x.Total));
   }
}

/// <summary>Rolls amounts recorded on any category up to an ancestor.</summary>
public sealed class CategoryRollup
{
   private readonly IReadOnlyDictionary<long, Category> _categories;
   private readonly Dictionary<long, long> _rootOf;

   public CategoryRollup(IReadOnlyDictionary<long, Category> categories)
   {
      _categories = categories;
      _rootOf = CategoryTree.RootOf(categories);
   }

   public long? RootOf(long? categoryId) =>
      categoryId.HasValue && _rootOf.TryGetValue(categoryId.Value, out var root) ? root : categoryId;

   /// <summary>The child of <paramref name="parentId"/> (a root when null) that contains the category; the category itself when it is the parent.</summary>
   public long? BranchUnder(long? parentId, long? categoryId)
   {
      if (!categoryId.HasValue) return null;
      if (parentId is null) return RootOf(categoryId);

      var current = categoryId.Value;
      for (var depth = 0; depth < 32; depth++)
      {
         if (current == parentId) return current;
         if (!_categories.TryGetValue(current, out var category) || !category.ParentID.HasValue) return null;
         if (category.ParentID == parentId) return current;
         current = category.ParentID.Value;
      }
      return null;
   }

   public string NameOf(long? categoryId, string fallback) =>
      categoryId.HasValue && _categories.TryGetValue(categoryId.Value, out var category) ? category.HierarchyText : fallback;
}
