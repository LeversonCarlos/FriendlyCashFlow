using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Insights;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Insights;

/// <summary>The month the "real" amounts are expressed in: the last one with a published price index.</summary>
/// <param name="Index">The short name of the price index of the workspace's currency: IPCA, CPI-U.</param>
public sealed record IndexReferenceDto(string Index, int Year, int Month)
{
   internal static IndexReferenceDto? Of(IndexSeries? series) => series is null ? null : new(series.Code, series.ReferenceYear, series.ReferenceMonth);
}

// ---------------------------------------------------------------------------------------------
// Years: each year side by side, in the money of the time and in today's money
// ---------------------------------------------------------------------------------------------

public sealed record GetYearsReportQuery(DateOnly From, DateOnly To) : IQuery<YearsReportDto>;

public sealed record RealAmountsDto(decimal Income, decimal Expense, decimal Net);

/// <param name="Months">Months of the period inside the year.</param>
/// <param name="Inflation">Price index accumulated in those months, as a fraction (0.0483 = 4.83%).</param>
/// <param name="Real">The amounts corrected to the money of the reference month.</param>
public sealed record YearTotalsDto(
   int Year, int Months, decimal Income, decimal Expense, decimal Net, decimal? SavingsRate, decimal? Inflation, RealAmountsDto? Real);

/// <param name="IndexAvailable">False when the currency of the workspace has no price index here, or it could not be obtained: the report comes without the corrected amounts.</param>
public sealed record YearsReportDto(bool IndexAvailable, IndexReferenceDto? Reference, IReadOnlyList<YearTotalsDto> Years);

internal sealed class GetYearsReportHandler(LedgerStatistics statistics, IndexRates indices) : IRequestHandler<GetYearsReportQuery, YearsReportDto>
{
   public async Task<YearsReportDto> Handle(GetYearsReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      var totals = await statistics.ByMonthAndCategoryAsync(start, end, ct);
      var prices = await indices.SeriesAsync(IndexKind.Prices, ct);

      var years = new List<YearTotalsDto>();
      foreach (var months in DateConvention.EachMonth(start, end).GroupBy(x => x.Year))
      {
         var ofYear = totals.Where(x => x.Month.Year == months.Key).ToList();
         var income = ofYear.Where(x => x.Type == EntryType.Income).Sum(x => x.Total);
         var expense = ofYear.Where(x => x.Type == EntryType.Expense).Sum(x => x.Total);
         RealAmountsDto? real = null;
         if (prices is not null)
         {
            var realIncome = Math.Round(ofYear.Where(x => x.Type == EntryType.Income).Sum(x => prices.ToReference(x.Month, x.Total)), 2);
            var realExpense = Math.Round(ofYear.Where(x => x.Type == EntryType.Expense).Sum(x => prices.ToReference(x.Month, x.Total)), 2);
            real = new RealAmountsDto(realIncome, realExpense, realIncome - realExpense);
         }
         years.Add(new YearTotalsDto(
            months.Key, months.Count(), income, expense, income - expense, Ratios.SavingsRate(income, expense), prices?.Accumulated(months), real));
      }
      return new YearsReportDto(prices is not null, IndexReferenceDto.Of(prices), years);
   }
}

// ---------------------------------------------------------------------------------------------
// Category share: how much of the income of each year a category took
// ---------------------------------------------------------------------------------------------

/// <param name="CategoryId">Shows the subcategories of this category; the top level when omitted.</param>
public sealed record GetCategoryShareReportQuery(DateOnly From, DateOnly To, EntryType Type = EntryType.Expense, long? CategoryId = null)
   : IQuery<CategoryShareReportDto>;

public sealed record YearIncomeExpenseDto(int Year, decimal Income, decimal Expense);

/// <param name="Real">The amount in the money of the reference month.</param>
/// <param name="ShareOfIncome">Amount divided by the income of that year, from 0 up; absent in a year without income.</param>
/// <param name="ShareOfExpense">Amount divided by the expenses of that year; expense categories only.</param>
public sealed record CategoryYearDto(int Year, decimal Amount, decimal? Real, decimal? ShareOfIncome, decimal? ShareOfExpense);

/// <param name="CategoryId">Absent for what has no category.</param>
/// <param name="Years">One item per year of the report, in order.</param>
public sealed record CategoryShareItemDto(long? CategoryId, string Text, bool HasChildren, decimal Total, IReadOnlyList<CategoryYearDto> Years);

/// <param name="Years">Income and expense of each year, of the whole workspace.</param>
/// <param name="Categories">Largest total first.</param>
public sealed record CategoryShareReportDto(
   EntryType Type, long? ParentId, string? ParentText, bool IndexAvailable, IndexReferenceDto? Reference,
   IReadOnlyList<YearIncomeExpenseDto> Years, IReadOnlyList<CategoryShareItemDto> Categories);

internal sealed class GetCategoryShareReportHandler(LedgerStatistics statistics, Lookups lookups, IndexRates indices)
   : IRequestHandler<GetCategoryShareReportQuery, CategoryShareReportDto>
{
   public async Task<CategoryShareReportDto> Handle(GetCategoryShareReportQuery request, CancellationToken ct)
   {
      var type = request.Type == EntryType.Income ? EntryType.Income : EntryType.Expense;
      var (start, end) = DateConvention.Months(request.From, request.To);
      var branches = await CategoryBranches.OpenAsync(lookups, request.CategoryId, ct);
      var totals = await statistics.ByMonthAndCategoryAsync(start, end, ct);
      var prices = await indices.SeriesAsync(IndexKind.Prices, ct);

      var years = DateConvention.EachMonth(start, end).Select(x => x.Year).Distinct()
         .Select(year => new YearIncomeExpenseDto(
            year,
            totals.Where(x => x.Month.Year == year && x.Type == EntryType.Income).Sum(x => x.Total),
            totals.Where(x => x.Month.Year == year && x.Type == EntryType.Expense).Sum(x => x.Total)))
         .ToList();

      var categories = totals.Where(x => x.Type == type)
         .Select(x => (Total: x, Branch: branches.Of(x.CategoryId)))
         .Where(x => x.Branch.Inside)
         .GroupBy(x => x.Branch.CategoryId)
         .Select(g => new CategoryShareItemDto(
            g.Key, branches.NameOf(g.Key), branches.HasChildren(g.Key), g.Sum(x => x.Total.Total),
            [.. years.Select(year =>
            {
               var ofYear = g.Where(x => x.Total.Month.Year == year.Year).Select(x => x.Total).ToList();
               var amount = ofYear.Sum(x => x.Total);
               return new CategoryYearDto(
                  year.Year, amount,
                  prices is null ? null : Math.Round(ofYear.Sum(x => prices.ToReference(x.Month, x.Total)), 2),
                  year.Income > 0 ? Math.Round(amount / year.Income, 4) : null,
                  type == EntryType.Expense && year.Expense > 0 ? Math.Round(amount / year.Expense, 4) : null);
            })]))
         .OrderByDescending(x => x.Total).ThenBy(x => x.Text)
         .ToList();

      return new CategoryShareReportDto(type, branches.Parent?.CategoryID, branches.Parent?.HierarchyText, prices is not null, IndexReferenceDto.Of(prices), years, categories);
   }
}

// ---------------------------------------------------------------------------------------------
// Compare: two periods, category by category
// ---------------------------------------------------------------------------------------------

/// <param name="Type">Only income or only expense categories; both when omitted.</param>
/// <param name="CategoryId">Compares the subcategories of this category; the top level when omitted.</param>
public sealed record ComparePeriodsQuery(DateOnly AFrom, DateOnly ATo, DateOnly BFrom, DateOnly BTo, EntryType? Type = null, long? CategoryId = null)
   : IQuery<PeriodComparisonDto>;

/// <param name="From">First day of the first month of the period.</param>
/// <param name="To">Last day of its last month.</param>
public sealed record PeriodTotalsDto(DateOnly From, DateOnly To, int Months, decimal Income, decimal Expense, decimal Net, decimal? SavingsRate);

/// <param name="Delta">B minus A.</param>
/// <param name="DeltaPercent">Delta divided by A; absent when A is zero.</param>
/// <param name="AMonthly">A per month of its period, to compare periods of different lengths.</param>
public sealed record ComparedCategoryDto(
   long? CategoryId, string Text, EntryType Type, bool HasChildren, decimal A, decimal B, decimal Delta, decimal? DeltaPercent,
   decimal AMonthly, decimal BMonthly);

/// <param name="Categories">Largest change first.</param>
public sealed record PeriodComparisonDto(PeriodTotalsDto A, PeriodTotalsDto B, IReadOnlyList<ComparedCategoryDto> Categories);

internal sealed class ComparePeriodsHandler(LedgerStatistics statistics, Lookups lookups) : IRequestHandler<ComparePeriodsQuery, PeriodComparisonDto>
{
   public async Task<PeriodComparisonDto> Handle(ComparePeriodsQuery request, CancellationToken ct)
   {
      var branches = await CategoryBranches.OpenAsync(lookups, request.CategoryId, ct);
      var (aStart, aEnd) = DateConvention.Months(request.AFrom, request.ATo);
      var (bStart, bEnd) = DateConvention.Months(request.BFrom, request.BTo);
      var a = await statistics.ByMonthAndCategoryAsync(aStart, aEnd, ct);
      var b = await statistics.ByMonthAndCategoryAsync(bStart, bEnd, ct);
      var (aMonths, bMonths) = (DateConvention.MonthsBetween(aStart, aEnd), DateConvention.MonthsBetween(bStart, bEnd));

      Dictionary<(EntryType Type, long? CategoryId), decimal> ByBranch(List<MonthCategoryTotal> totals) => totals
         .Where(x => request.Type is null || x.Type == request.Type)
         .Select(x => (Total: x, Branch: branches.Of(x.CategoryId)))
         .Where(x => x.Branch.Inside)
         .GroupBy(x => (x.Total.Type, x.Branch.CategoryId))
         .ToDictionary(g => g.Key, g => g.Sum(x => x.Total.Total));

      var (inA, inB) = (ByBranch(a), ByBranch(b));
      var categories = inA.Keys.Union(inB.Keys)
         .Select(key =>
         {
            var (before, after) = (inA.GetValueOrDefault(key), inB.GetValueOrDefault(key));
            return new ComparedCategoryDto(
               key.CategoryId, branches.NameOf(key.CategoryId), key.Type, branches.HasChildren(key.CategoryId),
               before, after, after - before, before != 0 ? Math.Round((after - before) / before, 4) : null,
               Math.Round(before / aMonths, 2), Math.Round(after / bMonths, 2));
         })
         .OrderByDescending(x => Math.Abs(x.Delta)).ThenBy(x => x.Text)
         .ToList();

      return new PeriodComparisonDto(Totals(a, aStart, aEnd, aMonths), Totals(b, bStart, bEnd, bMonths), categories);
   }

   private static PeriodTotalsDto Totals(List<MonthCategoryTotal> totals, DateTime start, DateTime end, int months)
   {
      var income = totals.Where(x => x.Type == EntryType.Income).Sum(x => x.Total);
      var expense = totals.Where(x => x.Type == EntryType.Expense).Sum(x => x.Total);
      return new PeriodTotalsDto(
         DateOnly.FromDateTime(start), DateOnly.FromDateTime(end.AddDays(-1)), months, income, expense, income - expense, Ratios.SavingsRate(income, expense));
   }
}

// ---------------------------------------------------------------------------------------------
// Seasonality: what each month of the year usually looks like
// ---------------------------------------------------------------------------------------------

public sealed record GetSeasonalityReportQuery(DateOnly From, DateOnly To) : IQuery<SeasonalityReportDto>;

/// <param name="Month">1 to 12.</param>
/// <param name="Samples">How many times that month happens in the period.</param>
public sealed record SeasonalMonthDto(
   int Month, int Samples, decimal MedianIncome, decimal MedianExpense, decimal AverageIncome, decimal AverageExpense, decimal MinExpense, decimal MaxExpense);

/// <param name="Years">Distinct years in the period.</param>
/// <param name="Months">Always twelve, January first.</param>
public sealed record SeasonalityReportDto(int Years, IReadOnlyList<SeasonalMonthDto> Months);

internal sealed class GetSeasonalityReportHandler(LedgerStatistics statistics) : IRequestHandler<GetSeasonalityReportQuery, SeasonalityReportDto>
{
   public async Task<SeasonalityReportDto> Handle(GetSeasonalityReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      var totals = await statistics.ByMonthAndCategoryAsync(start, end, ct);
      var months = DateConvention.EachMonth(start, end).Select(month => GetMonthInsightsHandler.MonthTotals(totals, month)).ToList();

      return new SeasonalityReportDto(
         months.Select(x => x.Year).Distinct().Count(),
         [.. Enumerable.Range(1, 12).Select(month =>
         {
            var samples = months.Where(x => x.Month == month).ToList();
            var (income, expense) = (samples.Select(x => x.Income).ToList(), samples.Select(x => x.Expense).ToList());
            return samples.Count == 0
               ? new SeasonalMonthDto(month, 0, 0, 0, 0, 0, 0, 0)
               : new SeasonalMonthDto(
                  month, samples.Count, Ratios.Median(income), Ratios.Median(expense),
                  Math.Round(income.Average(), 2), Math.Round(expense.Average(), 2), expense.Min(), expense.Max());
         })]);
   }
}

// ---------------------------------------------------------------------------------------------
// Recurring: what shows up almost every month, the floor of the budget
// ---------------------------------------------------------------------------------------------

/// <param name="Months">How many full months to look at (3 to 60), ending at the month before <paramref name="To"/>.</param>
/// <param name="MinMonths">In how many of them a description must appear to count as recurring.</param>
/// <param name="To">Today when omitted.</param>
public sealed record GetRecurringReportQuery(int Months = 12, int MinMonths = 9, DateOnly? To = null) : IQuery<RecurringReportDto>;

/// <param name="MonthlyAverage">Total divided by the months of the period.</param>
/// <param name="LastValue">Value of the most recent entry.</param>
/// <param name="FirstValue">Value of the first entry of the period.</param>
/// <param name="Change">How much the value moved from the first to the last entry, as a fraction; null when it cannot be said.</param>
/// <param name="Inflation">The price index accumulated between those two entries; null without an index.</param>
public sealed record RecurringItemDto(
   EntryType Type, string Text, long? CategoryId, string? CategoryText, int MonthsPresent, decimal MonthlyAverage, decimal Total,
   decimal LastValue, DateOnly LastDate, decimal FirstValue, DateOnly FirstDate, decimal? Change, decimal? Inflation);

/// <param name="MonthlyExpense">Sum of the monthly averages of the recurring expenses.</param>
/// <param name="Items">Largest monthly average first.</param>
/// <param name="PriceIndex">The price index of the workspace's currency the items are compared with; null when there is none.</param>
public sealed record RecurringReportDto(
   DateOnly From, DateOnly To, int Months, int MinMonths, decimal MonthlyExpense, decimal MonthlyIncome, IReadOnlyList<RecurringItemDto> Items,
   string? PriceIndex = null);

internal sealed class GetRecurringReportHandler(IAppDbContext db, Lookups lookups, DateConvention dates, IndexRates indices)
   : IRequestHandler<GetRecurringReportQuery, RecurringReportDto>
{
   public async Task<RecurringReportDto> Handle(GetRecurringReportQuery request, CancellationToken ct)
   {
      var months = Math.Clamp(request.Months, 3, 60);
      var minMonths = Math.Clamp(request.MinMonths, 1, months);
      var to = request.To ?? dates.Today;
      DateConvention.Month(to.Year, to.Month);
      var end = new DateTime(to.Year, to.Month, 1);
      var start = end.AddMonths(-months);

      var entries = await db.Entries.WithoutTransfers().Between(start, end)
         .Select(x => new { x.Type, x.Text, x.CategoryID, x.SearchDate, x.EntryValue, x.EntryID })
         .ToListAsync(ct);
      var categories = await lookups.CategoriesAsync(ct);
      var prices = await indices.SeriesAsync(IndexKind.Prices, ct);

      var items = entries
         .GroupBy(x => (x.Type, Text: x.Text.Trim().ToUpperInvariant(), x.CategoryID))
         .Select(g => (Entries: g.OrderBy(x => x.SearchDate).ThenBy(x => x.EntryID).ToList(), Months: g.Select(x => (x.SearchDate.Year, x.SearchDate.Month)).Distinct().Count()))
         .Where(x => x.Months >= minMonths)
         .Select(x =>
         {
            var (first, last) = (x.Entries[0], x.Entries[^1]);
            var total = x.Entries.Sum(e => e.EntryValue);
            // A bill is compared with the prices of the months it went through: those after its first entry, up to its last.
            var between = MonthsAfter(first.SearchDate, last.SearchDate).ToList();
            var moved = first.EntryValue > 0 && between.Count > 0;
            return new RecurringItemDto(
               (EntryType)last.Type, last.Text.Trim(), last.CategoryID,
               last.CategoryID.HasValue ? categories.GetValueOrDefault(last.CategoryID.Value)?.HierarchyText : null,
               x.Months, Math.Round(total / months, 2), total, last.EntryValue, DateOnly.FromDateTime(last.SearchDate),
               first.EntryValue, DateOnly.FromDateTime(first.SearchDate),
               moved ? Math.Round(last.EntryValue / first.EntryValue - 1, 4) : null,
               moved ? prices?.Accumulated(between) : null);
         })
         .OrderByDescending(x => x.MonthlyAverage).ThenBy(x => x.Text)
         .ToList();

      return new RecurringReportDto(
         DateOnly.FromDateTime(start), DateOnly.FromDateTime(end.AddDays(-1)), months, minMonths,
         items.Where(x => x.Type == EntryType.Expense).Sum(x => x.MonthlyAverage),
         items.Where(x => x.Type == EntryType.Income).Sum(x => x.MonthlyAverage),
         items, prices?.Code);
   }

   private static IEnumerable<DateTime> MonthsAfter(DateTime first, DateTime last)
   {
      var end = new DateTime(last.Year, last.Month, 1);
      for (var month = new DateTime(first.Year, first.Month, 1).AddMonths(1); month <= end; month = month.AddMonths(1)) yield return month;
   }
}

// ---------------------------------------------------------------------------------------------
// Inflation of the last months: what a bill would be if it only followed the prices
// ---------------------------------------------------------------------------------------------

/// <param name="Months">How many months back from the last one published, 1 to 120.</param>
public sealed record GetInflationQuery(int Months = 12) : IQuery<InflationDto>;

/// <param name="IndexAvailable">False when the currency of the workspace has no price index, or it could not be obtained.</param>
/// <param name="Rate">The index accumulated over those months, as a fraction: 0.0447 is 4.47%.</param>
/// <param name="Reference">The index and the last month it was published for.</param>
public sealed record InflationDto(bool IndexAvailable, int Months, decimal? Rate, IndexReferenceDto? Reference);

internal sealed class GetInflationHandler(IndexRates indices) : IRequestHandler<GetInflationQuery, InflationDto>
{
   public async Task<InflationDto> Handle(GetInflationQuery request, CancellationToken ct)
   {
      var months = Math.Clamp(request.Months, 1, 120);
      var prices = await indices.SeriesAsync(IndexKind.Prices, ct);
      if (prices is null) return new InflationDto(false, months, null, null);

      var last = new DateTime(prices.ReferenceYear, prices.ReferenceMonth, 1);
      var rate = prices.Accumulated(Enumerable.Range(0, months).Select(back => last.AddMonths(-back)));
      return new InflationDto(true, months, rate, IndexReferenceDto.Of(prices));
   }
}

// ---------------------------------------------------------------------------------------------
// Yield: what the investments paid, against the reference rate of the currency
// ---------------------------------------------------------------------------------------------

public sealed record GetYieldReportQuery(DateOnly From, DateOnly To) : IQuery<YieldReportDto>;

public sealed record AccountReferenceDto(long Id, string Text);

/// <param name="Yield">Income minus expenses recorded on the investment accounts in the year; transfers are not income.</param>
/// <param name="AverageBalance">Average of the balances those accounts held at the end of each month.</param>
/// <param name="Rate">Yield divided by the average balance; absent when there was no balance.</param>
/// <param name="Reference">Reference rate accumulated in the same months, as a fraction.</param>
/// <param name="PercentOfReference">Rate divided by the reference rate: 1.05 means 105% of it.</param>
public sealed record YieldYearDto(
   int Year, int Months, decimal Yield, decimal AverageBalance, decimal? Rate, decimal? Reference, decimal? PercentOfReference);

/// <param name="IndexAvailable">False when the currency of the workspace has no reference rate here, or it could not be obtained.</param>
/// <param name="Index">The short name of that reference rate: CDI, T-Bills.</param>
/// <param name="Accounts">The investment accounts considered, the ones no longer in use included.</param>
public sealed record YieldReportDto(bool IndexAvailable, string? Index, IReadOnlyList<AccountReferenceDto> Accounts, IReadOnlyList<YieldYearDto> Years);

internal sealed class GetYieldReportHandler(IAppDbContext db, IndexRates indices) : IRequestHandler<GetYieldReportQuery, YieldReportDto>
{
   public async Task<YieldReportDto> Handle(GetYieldReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      var accounts = await db.Accounts.AsNoTracking().Where(x => x.Type == (short)AccountType.Investment).OrderBy(x => x.Text).ToListAsync(ct);
      var ids = accounts.Select(x => x.AccountID).ToArray();
      var reference = await indices.SeriesAsync(IndexKind.Reference, ct);

      var earned = (await db.Entries.WithoutTransfers().Between(start, end)
            .Where(x => x.AccountID != null && ids.Contains(x.AccountID.Value))
            .GroupBy(x => new { x.SearchDate.Year, x.SearchDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Net = g.Sum(x => x.Type == (short)EntryType.Income ? x.EntryValue : -x.EntryValue) })
            .ToListAsync(ct))
         .ToDictionary(x => (x.Year, x.Month), x => x.Net);
      var balances = await db.Balances.AsNoTracking().Where(x => x.Date < end && ids.Contains(x.AccountID))
         .GroupBy(x => x.Date).Select(g => new { Date = g.Key, Paid = g.Sum(x => x.PaidValue) }).ToListAsync(ct);

      var balance = balances.Where(x => x.Date < start).Sum(x => x.Paid);
      var movement = balances.Where(x => x.Date >= start).ToDictionary(x => (x.Date.Year, x.Date.Month), x => x.Paid);
      var years = new List<YieldYearDto>();
      foreach (var months in DateConvention.EachMonth(start, end).GroupBy(x => x.Year))
      {
         decimal yield = 0, held = 0;
         foreach (var month in months)
         {
            balance += movement.GetValueOrDefault((month.Year, month.Month));
            held += balance;
            yield += earned.GetValueOrDefault((month.Year, month.Month));
         }
         var average = Math.Round(held / months.Count(), 2);
         decimal? rate = average > 0 ? Math.Round(yield / average, 4) : null;
         var accumulated = reference?.Accumulated(months);
         years.Add(new YieldYearDto(
            months.Key, months.Count(), yield, average, rate, accumulated,
            rate.HasValue && accumulated is > 0 ? Math.Round(rate.Value / accumulated.Value, 4) : null));
      }
      return new YieldReportDto(reference is not null, reference?.Code, [.. accounts.Select(x => new AccountReferenceDto(x.AccountID, x.Text))], years);
   }
}

// ---------------------------------------------------------------------------------------------
// Shared pieces
// ---------------------------------------------------------------------------------------------

internal static class Ratios
{
   public static decimal? SavingsRate(decimal income, decimal expense) => income > 0 ? Math.Round((income - expense) / income, 4) : null;

   public static decimal Median(IReadOnlyList<decimal> values)
   {
      if (values.Count == 0) return 0;
      var sorted = values.Order().ToList();
      var middle = sorted.Count / 2;
      return sorted.Count % 2 == 1 ? sorted[middle] : Math.Round((sorted[middle - 1] + sorted[middle]) / 2, 2);
   }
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

   public bool HasChildren(long? branch) => branch.HasValue && !IsParentItself(branch) && _parents.Contains(branch.Value);

   private bool IsParentItself(long? branch) => Parent is not null && branch == Parent.CategoryID;
}
