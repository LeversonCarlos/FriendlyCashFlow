using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Insights;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Budgets;

/// <param name="Spent">Realised in the month, subcategories included.</param>
/// <param name="Ratio">Spent ÷ budget; zero when there is no budget.</param>
/// <param name="Average">Monthly average of the six previous months.</param>
/// <param name="Source"><c>category</c> (set in v8), <c>legacy</c> (inherited from the previous version) or <c>none</c>.</param>
public sealed record BudgetLineDto(
   long CategoryId, string CategoryText, EntryType Type, int Level,
   decimal Budget, decimal Spent, decimal Remaining, decimal Ratio, decimal Average, string Source);

/// <param name="Budget">Sum of the expense budgets, counting nested budgets once.</param>
public sealed record BudgetDto(int Year, int Month, decimal Budget, decimal Spent, decimal Remaining, decimal Ratio, IReadOnlyList<BudgetLineDto> Lines);

/// <summary>Monthly budget by category against what was actually spent.</summary>
public sealed record GetBudgetQuery(int Year, int Month) : IQuery<BudgetDto>;

/// <summary>Sets the monthly budget of a category; an empty or zero value removes it.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record SetBudgetCommand(long CategoryId, decimal? Value) : ICommand<Unit>;

internal sealed class GetBudgetHandler(BudgetCalculator calculator) : IRequestHandler<GetBudgetQuery, BudgetDto>
{
   public Task<BudgetDto> Handle(GetBudgetQuery request, CancellationToken ct) => calculator.ComputeAsync(request.Year, request.Month, ct);
}

internal sealed class SetBudgetHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : IRequestHandler<SetBudgetCommand, Unit>
{
   public async Task<Unit> Handle(SetBudgetCommand request, CancellationToken ct)
   {
      var category = await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == request.CategoryId, ct) ?? throw Errors.NotFound("Categoria");
      var budget = await db.CategoryBudgets.FirstOrDefaultAsync(x => x.CategoryID == request.CategoryId, ct);

      if (request.Value is null or 0)
      {
         if (budget is not null) db.CategoryBudgets.Remove(budget);
      }
      else if (budget is null) db.CategoryBudgets.Add(CategoryBudget.For(user.ResourceId, category.CategoryID, request.Value.Value));
      else budget.Change(request.Value.Value);

      audit.Record("budget.set", category.CategoryID, $"{category.HierarchyText} · {Loc.Money(request.Value ?? 0)}");
      return Unit.Value;
   }
}

public sealed class BudgetCalculator(IAppDbContext db, LedgerStatistics statistics)
{
   private const int AverageMonths = 6;

   public async Task<BudgetDto> ComputeAsync(int year, int month, CancellationToken ct = default)
   {
      var (start, end) = DateConvention.Month(year, month);
      var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
      var (budgets, source) = await BudgetsAsync(ct);
      var totals = await statistics.ByMonthAndCategoryAsync(start.AddMonths(-AverageMonths), end, ct);

      var monthByCategory = Sum(totals.Where(x => x.Month == start));
      var historyByCategory = Sum(totals.Where(x => x.Month < start));

      var lines = new List<BudgetLineDto>();
      foreach (var category in categories.OrderBy(x => x.Type).ThenBy(x => x.HierarchyText))
      {
         var family = CategoryTree.WithDescendants(categories, [category.CategoryID]);
         var spent = family.Sum(id => monthByCategory.GetValueOrDefault(id));
         var average = Math.Round(family.Sum(id => historyByCategory.GetValueOrDefault(id)) / AverageMonths, 2);
         var hasBudget = budgets.TryGetValue(category.CategoryID, out var budget);

         // Besides what has a budget, show the top-level expense groups in use, as an invitation to set one.
         var worthShowing = hasBudget || (category.ParentID is null && category.Kind == EntryType.Expense && (spent > 0 || average > 0));
         if (!worthShowing) continue;
         lines.Add(new BudgetLineDto(
            category.CategoryID, category.HierarchyText, category.Kind, category.Level,
            budget, spent, budget - spent, budget > 0 ? Math.Round(spent / budget, 4) : 0, average, hasBudget ? source : "none"));
      }

      // A budget inside another budgeted category is a detail of it, not an addition.
      var byId = categories.ToDictionary(x => x.CategoryID);
      var counted = lines.Where(x => x.Type == EntryType.Expense && x.Budget > 0 && !HasBudgetedAncestor(x.CategoryId)).ToList();
      var totalBudget = counted.Sum(x => x.Budget);
      var totalSpent = counted.Sum(x => x.Spent);
      return new BudgetDto(year, month, totalBudget, totalSpent, totalBudget - totalSpent,
         totalBudget > 0 ? Math.Round(totalSpent / totalBudget, 4) : 0, lines);

      bool HasBudgetedAncestor(long categoryId)
      {
         var current = byId.GetValueOrDefault(categoryId);
         for (var depth = 0; depth < 32 && current?.ParentID is { } parentId; depth++)
         {
            if (budgets.ContainsKey(parentId)) return true;
            current = byId.GetValueOrDefault(parentId);
         }
         return false;
      }
   }

   /// <summary>Budgets set in v8; while there are none, the per-pattern budgets of the previous version, summed by category.</summary>
   private async Task<(Dictionary<long, decimal> Budgets, string Source)> BudgetsAsync(CancellationToken ct)
   {
      var current = await db.CategoryBudgets.AsNoTracking().ToDictionaryAsync(x => x.CategoryID, x => x.Value, ct);
      if (current.Count > 0) return (current, "category");

      var legacy = await db.LegacyBudgets
         .Join(db.Patterns, b => b.PatternID, p => p.PatternID, (b, p) => new { p.CategoryID, b.Value })
         .GroupBy(x => x.CategoryID)
         .Select(g => new { CategoryID = g.Key, Value = g.Sum(x => x.Value) })
         .ToDictionaryAsync(x => x.CategoryID, x => x.Value, ct);
      return (legacy, "legacy");
   }

   private static Dictionary<long, decimal> Sum(IEnumerable<MonthCategoryTotal> totals) => totals
      .Where(x => x.CategoryId.HasValue)
      .GroupBy(x => x.CategoryId!.Value)
      .ToDictionary(g => g.Key, g => g.Sum(x => x.Total));
}
