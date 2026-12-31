using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Insights;

/// <summary>Income or expense of one category in one month, in the accounts the reading counts. Transfers are never part of it.</summary>
public readonly record struct MonthCategoryTotal(DateTime Month, EntryType Type, long? CategoryId, decimal Total, decimal Pending);

/// <summary>What was recorded with one description, under one category, in one month.</summary>
public readonly record struct MonthDescriptionTotal(DateTime Month, string Text, long? CategoryId, decimal Total);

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

   public async Task<List<MonthDescriptionTotal>> ByMonthAndDescriptionAsync(EntryType type, DateTime start, DateTime end, CancellationToken ct = default)
   {
      var rows = await db.Entries
         .WithoutTransfers()
         .Counted(counted)
         .Between(start, end)
         .Where(x => x.Type == (short)type)
         .GroupBy(x => new { x.SearchDate.Year, x.SearchDate.Month, x.Text, x.CategoryID })
         .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Text, g.Key.CategoryID, Total = g.Sum(x => x.EntryValue) })
         .ToListAsync(ct);
      return [.. rows.Select(x => new MonthDescriptionTotal(new DateTime(x.Year, x.Month, 1), x.Text, x.CategoryID, x.Total))];
   }

   /// <summary>The first month between the two dates with an entry of any kind but a transfer.</summary>
   public async Task<DateTime?> FirstMonthAsync(DateTime start, DateTime end, CancellationToken ct = default)
   {
      var first = await db.Entries.WithoutTransfers().Counted(counted).Between(start, end).MinAsync(x => (DateTime?)x.SearchDate, ct);
      return first is { } date ? new DateTime(date.Year, date.Month, 1) : null;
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

/// <summary>
/// One level of the category tree: the top level, or the children of a category. Says which item of
/// that level an amount belongs to, and how the item is called.
/// </summary>
internal sealed class CategoryBranches
{
   private readonly IReadOnlyDictionary<long, Category> _categories;
   private readonly CategoryRollup _rollup;
   private readonly HashSet<long> _parents;

   private CategoryBranches(IReadOnlyDictionary<long, Category> categories, Category? parent)
   {
      _categories = categories;
      _rollup = new CategoryRollup(categories);
      _parents = [.. categories.Values.Where(x => x.ParentID.HasValue).Select(x => x.ParentID!.Value)];
      Parent = parent;
   }

   public Category? Parent { get; }

   public static async Task<CategoryBranches> OpenAsync(Lookups lookups, long? parentId, CancellationToken ct)
   {
      var categories = await lookups.CategoriesAsync(ct);
      Category? parent = null;
      if (parentId is > 0 && !categories.TryGetValue(parentId.Value, out parent)) throw Errors.NotFound("Categoria");
      return new CategoryBranches(categories, parent);
   }

   /// <summary>Below a parent, what is recorded directly on it is an item of its own; at the top, so is what has no category.</summary>
   public (long? CategoryId, bool Inside) Of(long? categoryId)
   {
      var branch = _rollup.BranchUnder(Parent?.CategoryID, categoryId);
      return (branch, Parent is null || branch.HasValue);
   }

   public string NameOf(long? branch) =>
      branch is null ? Loc.T("Sem categoria")
      : IsParentItself(branch) ? Loc.T("{0} (direto)", Parent!.Text)
      : _categories.GetValueOrDefault(branch.Value)?.Text ?? "?";

   /// <summary>The whole path of a category, "Refeições / Pães e Doces".</summary>
   public string PathOf(long? categoryId) => _rollup.NameOf(categoryId, Loc.T("Sem categoria"));

   public bool HasChildren(long? branch) => branch.HasValue && !IsParentItself(branch) && _parents.Contains(branch.Value);

   private bool IsParentItself(long? branch) => Parent is not null && branch == Parent.CategoryID;
}

/// <summary>The months of a period an average may count: from the first with anything recorded to the current one.</summary>
internal readonly record struct LivedMonths(DateTime First, DateTime Last)
{
   public int Count => DateConvention.MonthsBetween(First, Last) + 1;

   public bool Has(DateTime month) => month >= First && month <= Last;

   /// <param name="recorded">First month of the period with an entry; none when it is empty.</param>
   public static LivedMonths Of(DateTime start, DateTime end, DateTime? recorded, DateOnly today)
   {
      var (first, last) = (recorded ?? start, end.AddMonths(-1));
      var now = new DateTime(today.Year, today.Month, 1);
      // A period that is all ahead has only what is scheduled: every month of it counts.
      return new LivedMonths(first, last > now && first <= now ? now : last);
   }
}
