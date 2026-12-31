using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Insights;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Budgets;

public sealed record BudgetLineDto(
   long CategoryId, string CategoryText, EntryType Type, int Level,
   decimal Budget, decimal Spent, decimal Remaining, decimal Ratio, decimal Average, string Source);

public sealed record BudgetDto(
   int Year, int Month, decimal Budget, decimal Spent, decimal Remaining, decimal Ratio, IReadOnlyList<BudgetLineDto> Lines, int Months = 1);

public sealed record GetBudgetQuery(int Year, int Month) : IQuery<BudgetDto>;

public sealed record GetPeriodBudgetQuery(DateOnly From, DateOnly To) : IQuery<BudgetDto>;

public sealed record GetBudgetReportQuery(DateOnly From, DateOnly To) : IQuery<BudgetReportDto>;

public sealed record BudgetReportLineDto(
   long CategoryId, string CategoryText, int Level, decimal Budget,
   IReadOnlyList<decimal> Monthly, decimal Average, int MonthsOver, decimal Excess, bool Counted);

public sealed record BudgetUnplannedDto(long? CategoryId, string CategoryText, IReadOnlyList<decimal> Monthly, decimal Total);

public sealed record BudgetReportDto(
   IReadOnlyList<ReportMonthDto> Months, decimal Budget,
   IReadOnlyList<decimal> Monthly, decimal Average, int MonthsOver, decimal Excess,
   IReadOnlyList<BudgetReportLineDto> Lines, IReadOnlyList<BudgetUnplannedDto> Unplanned);

[RequireRole(WorkspaceRole.Editor)]
public sealed record SetBudgetCommand(long CategoryId, decimal? Value) : ICommand<Unit>;

internal sealed class GetBudgetHandler(BudgetCalculator calculator)
   : IRequestHandler<GetBudgetQuery, BudgetDto>, IRequestHandler<GetPeriodBudgetQuery, BudgetDto>
{
   public Task<BudgetDto> Handle(GetBudgetQuery request, CancellationToken ct) => calculator.ComputeAsync(request.Year, request.Month, ct);

   public Task<BudgetDto> Handle(GetPeriodBudgetQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      return calculator.ComputeAsync(start, end, ct);
   }
}

internal sealed class GetBudgetReportHandler(BudgetCalculator calculator) : IRequestHandler<GetBudgetReportQuery, BudgetReportDto>
{
   public Task<BudgetReportDto> Handle(GetBudgetReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      return calculator.HistoryAsync(start, end, ct);
   }
}

internal sealed class SetBudgetHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit, BudgetCalculator calculator) : IRequestHandler<SetBudgetCommand, Unit>
{
   public async Task<Unit> Handle(SetBudgetCommand request, CancellationToken ct)
   {
      var category = await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == request.CategoryId, ct) ?? throw Errors.NotFound("Categoria");
      var budget = await db.CategoryBudgets.FirstOrDefaultAsync(x => x.CategoryID == request.CategoryId, ct);

      if (request.Value is null or 0)
      {
         // Stored as zero, otherwise the ceiling of version 6 would come back.
         if ((await calculator.InheritedAsync(ct)).ContainsKey(category.CategoryID))
         {
            if (budget is null) db.CategoryBudgets.Add(CategoryBudget.For(user.ResourceId, category.CategoryID, 0));
            else budget.Change(0);
         }
         else if (budget is not null) db.CategoryBudgets.Remove(budget);
      }
      else if (budget is null) db.CategoryBudgets.Add(CategoryBudget.For(user.ResourceId, category.CategoryID, request.Value.Value));
      else budget.Change(request.Value.Value);

      audit.Record("budget.set", category.CategoryID, $"{category.HierarchyText} · {Loc.Money(request.Value ?? 0)}");
      return Unit.Value;
   }
}

public sealed class BudgetCalculator(IAppDbContext db, LedgerStatistics statistics)
{
   private const int AverageMonths = 12;

   public Task<BudgetDto> ComputeAsync(int year, int month, CancellationToken ct = default)
   {
      var (start, end) = DateConvention.Month(year, month);
      return ComputeAsync(start, end, ct);
   }

   public async Task<BudgetDto> ComputeAsync(DateTime start, DateTime end, CancellationToken ct = default)
   {
      var months = Math.Max(1, DateConvention.MonthsBetween(start, end));
      var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
      var (budgets, set) = await BudgetsAsync(ct);
      var totals = await statistics.ByMonthAndCategoryAsync(start.AddMonths(-AverageMonths), end, ct);

      var monthByCategory = Sum(totals.Where(x => x.Month >= start));
      var historyByCategory = Sum(totals.Where(x => x.Month < start));

      var lines = new List<BudgetLineDto>();
      foreach (var category in categories.OrderBy(x => x.Type).ThenBy(x => x.HierarchyText))
      {
         var family = CategoryTree.WithDescendants(categories, [category.CategoryID]);
         var spent = family.Sum(id => monthByCategory.GetValueOrDefault(id));
         var average = Math.Round(family.Sum(id => historyByCategory.GetValueOrDefault(id)) / AverageMonths, 2);
         var hasBudget = budgets.TryGetValue(category.CategoryID, out var ceiling);
         var budget = ceiling * months;

         var worthShowing = hasBudget || (category.ParentID is null && category.Kind == EntryType.Expense && (spent > 0 || average > 0));
         if (!worthShowing) continue;
         lines.Add(new BudgetLineDto(
            category.CategoryID, category.HierarchyText, category.Kind, category.Level,
            budget, spent, budget - spent, budget > 0 ? Math.Round(spent / budget, 4) : 0, average, !hasBudget ? "none" : set.Contains(category.CategoryID) ? "category" : "legacy"));
      }

      var byId = categories.ToDictionary(x => x.CategoryID);
      var counted = lines
         .Where(x => x.Type == EntryType.Expense && x.Budget > 0 && !CategoryTree.Ancestors(byId, x.CategoryId).Any(budgets.ContainsKey))
         .ToList();
      var totalBudget = counted.Sum(x => x.Budget);
      var totalSpent = counted.Sum(x => x.Spent);
      return new BudgetDto(start.Year, start.Month, totalBudget, totalSpent, totalBudget - totalSpent,
         totalBudget > 0 ? Math.Round(totalSpent / totalBudget, 4) : 0, lines, months);
   }

   public async Task<BudgetReportDto> HistoryAsync(DateTime start, DateTime end, CancellationToken ct = default)
   {
      var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
      var byId = categories.ToDictionary(x => x.CategoryID);
      var (budgets, _) = await BudgetsAsync(ct);
      var totals = await statistics.ByMonthAndCategoryAsync(start, end, ct);
      var months = DateConvention.EachMonth(start, end).ToList();
      var expenses = totals.Where(x => x.Type == EntryType.Expense).ToList();
      var spentByMonth = months.Select(month => Sum(expenses.Where(x => x.Month == month))).ToList();

      var lines = new List<BudgetReportLineDto>();
      foreach (var category in categories.Where(x => x.Kind == EntryType.Expense).OrderBy(x => x.HierarchyText))
      {
         if (!budgets.TryGetValue(category.CategoryID, out var budget) || budget <= 0) continue;
         var family = CategoryTree.WithDescendants(categories, [category.CategoryID]);
         var monthly = spentByMonth.Select(spent => family.Sum(id => spent.GetValueOrDefault(id))).ToList();
         var counted = !CategoryTree.Ancestors(byId, category.CategoryID).Any(budgets.ContainsKey);
         lines.Add(new BudgetReportLineDto(
            category.CategoryID, category.HierarchyText, category.Level, budget, monthly,
            Math.Round(monthly.Average(), 2), monthly.Count(x => x > budget), monthly.Sum(x => Math.Max(0, x - budget)), counted));
      }

      var ceilings = lines.Where(x => x.Counted).ToList();
      var total = ceilings.Sum(x => x.Budget);
      var spent = months.Select((_, index) => ceilings.Sum(x => x.Monthly[index])).ToList();
      return new BudgetReportDto(
         [.. months.Select(x => new ReportMonthDto(x.Year, x.Month))], total, spent,
         spent.Count > 0 ? Math.Round(spent.Average(), 2) : 0, spent.Count(x => x > total), spent.Sum(x => Math.Max(0, x - total)), lines,
         Unplanned(expenses, months, byId, budgets));
   }

   private static List<BudgetUnplannedDto> Unplanned(
      List<MonthCategoryTotal> expenses, List<DateTime> months, Dictionary<long, Category> byId, Dictionary<long, decimal> budgets)
   {
      bool Covered(long id) => budgets.GetValueOrDefault(id) > 0 || CategoryTree.Ancestors(byId, id).Any(x => budgets.GetValueOrDefault(x) > 0);

      return [.. expenses
         .Where(x => x.CategoryId is null || !Covered(x.CategoryId.Value))
         .GroupBy(x => x.CategoryId)
         .Select(group => new BudgetUnplannedDto(
            group.Key,
            group.Key is { } id && byId.TryGetValue(id, out var category) ? category.HierarchyText : Loc.T("Sem categoria"),
            [.. months.Select(month => group.Where(x => x.Month == month).Sum(x => x.Total))],
            group.Sum(x => x.Total)))
         .Where(x => x.Total > 0)
         .OrderByDescending(x => x.Total)];
   }

   private async Task<(Dictionary<long, decimal> Budgets, HashSet<long> Set)> BudgetsAsync(CancellationToken ct)
   {
      var current = await db.CategoryBudgets.AsNoTracking().ToDictionaryAsync(x => x.CategoryID, x => x.Value, ct);
      var budgets = await InheritedAsync(ct);
      foreach (var (categoryId, value) in current)
      {
         if (value > 0) budgets[categoryId] = value;
         else budgets.Remove(categoryId);
      }
      return (budgets, [.. current.Keys]);
   }

   public Task<Dictionary<long, decimal>> InheritedAsync(CancellationToken ct) => db.LegacyBudgets
      .Join(db.Patterns, b => b.PatternID, p => p.PatternID, (b, p) => new { p.CategoryID, b.Value })
      .GroupBy(x => x.CategoryID)
      .Select(g => new { CategoryID = g.Key, Value = g.Sum(x => x.Value) })
      .Where(x => x.Value > 0)
      .ToDictionaryAsync(x => x.CategoryID, x => x.Value, ct);

   private static Dictionary<long, decimal> Sum(IEnumerable<MonthCategoryTotal> totals) => totals
      .Where(x => x.CategoryId.HasValue)
      .GroupBy(x => x.CategoryId!.Value)
      .ToDictionary(g => g.Key, g => g.Sum(x => x.Total));
}
