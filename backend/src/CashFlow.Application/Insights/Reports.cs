using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Insights;

// ---------------------------------------------------------------------------------------------
// Cash flow: income, expense and result month by month
// ---------------------------------------------------------------------------------------------

public sealed record GetCashflowReportQuery(DateOnly From, DateOnly To) : IQuery<CashflowReportDto>;

/// <param name="Accumulated">Running sum of the monthly results since the first month of the report.</param>
/// <param name="Balance">
/// What the accounts in use hold together at the end of the month, counting what is still open: the same
/// figure the net worth report projects. It walks with <paramref name="Net"/>, except in a month that moved
/// money to or from an account since taken out of use.
/// </param>
public sealed record CashflowMonthDto(int Year, int Month, decimal Income, decimal Expense, decimal Net, decimal Accumulated, decimal Balance);

/// <param name="OpeningBalance">
/// What the accounts in use held together before the first month, counting what was still open. A period
/// that loses money does not start from nothing: this is what the losses are taken from.
/// </param>
/// <param name="AverageFrom">
/// First month the averages count: the first of the period with anything recorded. A ledger of two years read
/// over ten is not divided by ten.
/// </param>
/// <param name="AverageTo">Last month the averages count: the current one, when the period goes past it.</param>
public sealed record CashflowReportDto(
   IReadOnlyList<CashflowMonthDto> Months,
   decimal Income, decimal Expense, decimal Net,
   decimal AverageIncome, decimal AverageExpense, decimal OpeningBalance, DateOnly AverageFrom, DateOnly AverageTo);

internal sealed class GetCashflowReportHandler(IAppDbContext db, LedgerStatistics statistics, Lookups lookups, CountedAccounts counted, DateConvention dates) : IRequestHandler<GetCashflowReportQuery, CashflowReportDto>
{
   public async Task<CashflowReportDto> Handle(GetCashflowReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      var totals = await statistics.ByMonthAndCategoryAsync(start, end, ct);

      // The same accounts as on the dashboard and in the net worth: the three screens agree on the balance.
      var inUse = (await lookups.AccountsAsync(ct)).Values.Where(counted.Counts).Select(x => x.AccountID).ToArray();
      var movements = await db.Balances.AsNoTracking()
         .Where(x => x.Date < end && inUse.Contains(x.AccountID))
         .GroupBy(x => x.Date)
         .Select(g => new { Date = g.Key, Total = g.Sum(x => x.TotalValue) })
         .ToListAsync(ct);
      var opening = movements.Where(x => x.Date < start).Sum(x => x.Total);
      var ofMonth = movements.Where(x => x.Date >= start).ToDictionary(x => x.Date, x => x.Total);

      var months = new List<CashflowMonthDto>();
      var (accumulated, balance) = (0m, opening);
      foreach (var month in DateConvention.EachMonth(start, end))
      {
         var row = GetMonthInsightsHandler.MonthTotals(totals, month);
         accumulated += row.Net;
         balance += ofMonth.GetValueOrDefault(month);
         months.Add(new CashflowMonthDto(row.Year, row.Month, row.Income, row.Expense, row.Net, accumulated, balance));
      }

      var income = months.Sum(x => x.Income);
      var expense = months.Sum(x => x.Expense);
      var lived = LivedMonths.Of(start, end, await statistics.FirstMonthAsync(start, end, ct), dates.Today);
      var past = months.Where(x => lived.Has(new DateTime(x.Year, x.Month, 1))).ToList();
      return new CashflowReportDto(
         months, income, expense, income - expense,
         Math.Round(past.Sum(x => x.Income) / lived.Count, 2), Math.Round(past.Sum(x => x.Expense) / lived.Count, 2), opening,
         DateOnly.FromDateTime(lived.First), DateOnly.FromDateTime(lived.Last));
   }
}

// ---------------------------------------------------------------------------------------------
// Categories: where the money goes (or comes from), one level of the tree at a time
// ---------------------------------------------------------------------------------------------

/// <summary>What each line of the category report is.</summary>
public enum CategoryReportLine : short
{
   Category,
   Description
}

/// <param name="ParentId">Looks inside this category; the whole ledger when omitted.</param>
/// <param name="By">One line per subcategory, or one per description written on the entries, whatever its category.</param>
public sealed record GetCategoryReportQuery(
   DateOnly From, DateOnly To, EntryType Type = EntryType.Expense, long? ParentId = null, CategoryReportLine By = CategoryReportLine.Category)
   : IQuery<CategoryReportDto>
{
   /// <summary>Descriptions listed on their own; the smaller ones are added up in the last line.</summary>
   public const int MaxDescriptions = 50;
}

/// <param name="CategoryText">Of a description: the category most of it was recorded under.</param>
/// <param name="Share">Part of the total, from 0 to 1.</param>
/// <param name="CumulativeShare">Share accumulated from the largest item down (Pareto).</param>
/// <param name="Previous">Total in the months right before, as many as the report has.</param>
/// <param name="Monthly">One amount per month of the report, in order.</param>
/// <param name="HasChildren">The item can be opened to see its subcategories.</param>
public sealed record CategoryReportItemDto(
   long? CategoryId, string Text, string? CategoryText, bool HasChildren, decimal Total, decimal Share, decimal CumulativeShare,
   decimal Previous, decimal MonthlyAverage, IReadOnlyList<decimal> Monthly);

public sealed record ReportMonthDto(int Year, int Month);

/// <param name="PreviousFrom">First day of the period each item is compared with.</param>
/// <param name="Folded">How many descriptions the last item adds up; zero when all are listed.</param>
/// <param name="AverageFrom">First month the averages count: the first of the period with anything recorded.</param>
/// <param name="AverageTo">Last month the averages count: the current one, when the period goes past it.</param>
public sealed record CategoryReportDto(
   EntryType Type, long? ParentId, string? ParentText, decimal Total, decimal PreviousTotal, DateOnly PreviousFrom, DateOnly PreviousTo,
   int Folded, DateOnly AverageFrom, DateOnly AverageTo, IReadOnlyList<ReportMonthDto> Months, IReadOnlyList<CategoryReportItemDto> Items);

internal sealed class GetCategoryReportHandler(LedgerStatistics statistics, Lookups lookups, DateConvention dates)
   : IRequestHandler<GetCategoryReportQuery, CategoryReportDto>
{
   private sealed record Line(long? CategoryId, string Text, string? CategoryText, bool HasChildren, IReadOnlyDictionary<DateTime, decimal> ByMonth);

   public async Task<CategoryReportDto> Handle(GetCategoryReportQuery request, CancellationToken ct)
   {
      var type = request.Type == EntryType.Income ? EntryType.Income : EntryType.Expense;
      var (start, end) = DateConvention.Months(request.From, request.To);
      var before = start.AddMonths(-DateConvention.MonthsBetween(start, end));
      var branches = await CategoryBranches.OpenAsync(lookups, request.ParentId, ct);
      var months = DateConvention.EachMonth(start, end).ToList();
      var lived = LivedMonths.Of(start, end, await statistics.FirstMonthAsync(start, end, ct), dates.Today);

      var lines = request.By == CategoryReportLine.Description
         ? await DescriptionsAsync(type, before, end, branches, ct)
         : await CategoriesAsync(type, before, end, branches, ct);
      var ranked = lines
         .Select(x => (Line: x, Total: x.ByMonth.Where(m => m.Key >= start).Sum(m => m.Value), Previous: x.ByMonth.Where(m => m.Key < start).Sum(m => m.Value)))
         .OrderByDescending(x => x.Total).ThenByDescending(x => x.Previous).ThenBy(x => x.Line.Text)
         .ToList();

      var folded = request.By == CategoryReportLine.Description ? Math.Max(0, ranked.Count - GetCategoryReportQuery.MaxDescriptions) : 0;
      if (folded > 0)
      {
         var rest = ranked[GetCategoryReportQuery.MaxDescriptions..];
         var together = rest.SelectMany(x => x.Line.ByMonth).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Value));
         ranked = [.. ranked[..GetCategoryReportQuery.MaxDescriptions],
            (new Line(null, Loc.T("Outras {0} descrições", folded), null, false, together), rest.Sum(x => x.Total), rest.Sum(x => x.Previous))];
      }

      var (total, cumulative) = (ranked.Sum(x => x.Total), 0m);
      var items = new List<CategoryReportItemDto>(ranked.Count);
      foreach (var (line, amount, previous) in ranked)
      {
         cumulative += amount;
         items.Add(new CategoryReportItemDto(
            line.CategoryId, line.Text, line.CategoryText, line.HasChildren, amount,
            total > 0 ? Math.Round(amount / total, 4) : 0,
            total > 0 ? Math.Round(cumulative / total, 4) : 0,
            previous,
            Math.Round(line.ByMonth.Where(x => lived.Has(x.Key)).Sum(x => x.Value) / lived.Count, 2),
            [.. months.Select(month => line.ByMonth.GetValueOrDefault(month))]));
      }

      return new CategoryReportDto(
         type, branches.Parent?.CategoryID, branches.Parent?.HierarchyText, total, ranked.Sum(x => x.Previous),
         DateOnly.FromDateTime(before), DateOnly.FromDateTime(start.AddDays(-1)), folded,
         DateOnly.FromDateTime(lived.First), DateOnly.FromDateTime(lived.Last),
         [.. months.Select(x => new ReportMonthDto(x.Year, x.Month))], items);
   }

   private async Task<List<Line>> CategoriesAsync(EntryType type, DateTime from, DateTime end, CategoryBranches branches, CancellationToken ct) =>
      [.. (await statistics.ByMonthAndCategoryAsync(from, end, ct))
         .Where(x => x.Type == type)
         .Select(x => (Total: x, Branch: branches.Of(x.CategoryId)))
         .Where(x => x.Branch.Inside)
         .GroupBy(x => x.Branch.CategoryId)
         .Select(g => new Line(g.Key, branches.NameOf(g.Key), null, branches.HasChildren(g.Key), ByMonth(g.Select(x => (x.Total.Month, x.Total.Total)))))];

   /// <summary>The same words written in another case are the same thing; the latest way of writing them is shown.</summary>
   private async Task<List<Line>> DescriptionsAsync(EntryType type, DateTime from, DateTime end, CategoryBranches branches, CancellationToken ct) =>
      [.. (await statistics.ByMonthAndDescriptionAsync(type, from, end, ct))
         .Where(x => branches.Of(x.CategoryId).Inside)
         .GroupBy(x => x.Text.Trim().ToUpperInvariant())
         .Select(g =>
         {
            var category = g.GroupBy(x => x.CategoryId).OrderByDescending(x => x.Sum(y => y.Total)).First().Key;
            return new Line(category, g.MaxBy(x => x.Month).Text.Trim(), branches.PathOf(category), false, ByMonth(g.Select(x => (x.Month, x.Total))));
         })];

   private static Dictionary<DateTime, decimal> ByMonth(IEnumerable<(DateTime Month, decimal Total)> amounts) =>
      amounts.GroupBy(x => x.Month).ToDictionary(g => g.Key, g => g.Sum(x => x.Total));
}

// ---------------------------------------------------------------------------------------------
// Net worth: what the accounts held at the end of each month
// ---------------------------------------------------------------------------------------------

public sealed record GetNetWorthReportQuery(DateOnly From, DateOnly To) : IQuery<NetWorthReportDto>;

/// <param name="Balance">Settled balance of the accounts in use at the end of the month.</param>
/// <param name="Projected">Balance counting what was still pending.</param>
public sealed record NetWorthMonthDto(int Year, int Month, decimal Balance, decimal Projected, IReadOnlyList<AccountTypeBalanceDto> ByType);

public sealed record AccountTypeBalanceDto(AccountType Type, decimal Balance);

/// <param name="Opening">Settled balance right before the period.</param>
/// <param name="Balance">Settled balance at its end.</param>
public sealed record AccountNetWorthDto(long AccountId, string Text, AccountType Type, decimal Opening, decimal Balance);

/// <param name="Opening">What the accounts held together right before the period.</param>
/// <param name="Change">From there to the end of it.</param>
/// <param name="Accounts">One line per account that held anything at either end, by type and then by name.</param>
public sealed record NetWorthReportDto(IReadOnlyList<NetWorthMonthDto> Months, decimal Opening, decimal Change, IReadOnlyList<AccountNetWorthDto> Accounts);

internal sealed class GetNetWorthReportHandler(IAppDbContext db, Lookups lookups, CountedAccounts counted) : IRequestHandler<GetNetWorthReportQuery, NetWorthReportDto>
{
   public async Task<NetWorthReportDto> Handle(GetNetWorthReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      var accounts = await lookups.AccountsAsync(ct);
      // The accounts in use, as on the dashboard: one taken out of use is no longer money to count on.
      var inUse = accounts.Values.Where(counted.Counts).Select(x => x.AccountID).ToArray();
      var balances = await db.Balances.AsNoTracking()
         .Where(x => x.Date < end && inUse.Contains(x.AccountID))
         .Select(x => new { x.AccountID, x.Date, x.PaidValue, x.TotalValue })
         .ToListAsync(ct);

      var paid = new Dictionary<long, decimal>();
      var projected = 0m;
      foreach (var row in balances.Where(x => x.Date < start))
      {
         paid[row.AccountID] = paid.GetValueOrDefault(row.AccountID) + row.PaidValue;
         projected += row.TotalValue;
      }

      var opening = paid.ToDictionary();
      var byMonth = balances.Where(x => x.Date >= start).ToLookup(x => x.Date);
      var months = new List<NetWorthMonthDto>();
      foreach (var month in DateConvention.EachMonth(start, end))
      {
         foreach (var row in byMonth[month])
         {
            paid[row.AccountID] = paid.GetValueOrDefault(row.AccountID) + row.PaidValue;
            projected += row.TotalValue;
         }
         var byType = paid
            .GroupBy(x => accounts.GetValueOrDefault(x.Key)?.Kind ?? AccountType.General)
            .Select(g => new AccountTypeBalanceDto(g.Key, g.Sum(x => x.Value)))
            .OrderBy(x => x.Type)
            .ToList();
         months.Add(new NetWorthMonthDto(month.Year, month.Month, paid.Values.Sum(), projected, byType));
      }

      var held = accounts.Values
         .Select(x => new AccountNetWorthDto(x.AccountID, x.Text, x.Kind, opening.GetValueOrDefault(x.AccountID), paid.GetValueOrDefault(x.AccountID)))
         .Where(x => x.Opening != 0 || x.Balance != 0)
         .OrderBy(x => x.Type).ThenBy(x => x.Text)
         .ToList();
      return new NetWorthReportDto(months, opening.Values.Sum(), paid.Values.Sum() - opening.Values.Sum(), held);
   }
}

// ---------------------------------------------------------------------------------------------
// Yield: what the investments paid
// ---------------------------------------------------------------------------------------------

public sealed record GetYieldReportQuery(DateOnly From, DateOnly To) : IQuery<YieldReportDto>;

public sealed record AccountReferenceDto(long Id, string Text);

/// <param name="Yield">Income minus expenses recorded on the investment accounts in the year; transfers are not income.</param>
/// <param name="AverageBalance">Average of the balances those accounts held at the end of each month.</param>
/// <param name="Rate">Yield divided by the average balance; absent when there was no balance.</param>
public sealed record YieldYearDto(int Year, int Months, decimal Yield, decimal AverageBalance, decimal? Rate);

/// <param name="Accounts">The investment accounts in use.</param>
public sealed record YieldReportDto(IReadOnlyList<AccountReferenceDto> Accounts, IReadOnlyList<YieldYearDto> Years);

internal sealed class GetYieldReportHandler(IAppDbContext db, CountedAccounts counted) : IRequestHandler<GetYieldReportQuery, YieldReportDto>
{
   public async Task<YieldReportDto> Handle(GetYieldReportQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Months(request.From, request.To);
      var accounts = await counted.Query.AsNoTracking().Where(x => x.Type == (short)AccountType.Investment).OrderBy(x => x.Text).ToListAsync(ct);
      var ids = accounts.Select(x => x.AccountID).ToArray();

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
         years.Add(new YieldYearDto(months.Key, months.Count(), yield, average, average > 0 ? Math.Round(yield / average, 4) : null));
      }
      return new YieldReportDto([.. accounts.Select(x => new AccountReferenceDto(x.AccountID, x.Text))], years);
   }
}

// ---------------------------------------------------------------------------------------------
// Commitments: what is scheduled for the coming months, and what the bills without end will bring
// ---------------------------------------------------------------------------------------------

/// <param name="Months">How many months ahead, starting at the current one (1 to 120). Ignored when the dates are given.</param>
/// <param name="From">Any day of the first month to look at; the current month when omitted.</param>
/// <param name="To">Any day of the last month to look at.</param>
public sealed record GetCommitmentsQuery(int Months = 12, DateOnly? From = null, DateOnly? To = null) : IQuery<CommitmentsDto>;

/// <param name="Installments">Pending expenses that belong to a series with an end.</param>
/// <param name="Fixed">Pending expenses of open-ended series (rent, subscriptions), with the months they have not scheduled yet.</param>
/// <param name="OneOff">Pending expenses that do not repeat.</param>
public sealed record CommitmentMonthDto(int Year, int Month, decimal Income, decimal Installments, decimal Fixed, decimal OneOff, decimal Net);

public sealed record CommitmentsDto(IReadOnlyList<CommitmentMonthDto> Months, decimal Income, decimal Expense, decimal InstallmentsRemaining);

internal sealed class GetCommitmentsHandler(IAppDbContext db, DateConvention dates, CountedAccounts counted) : IRequestHandler<GetCommitmentsQuery, CommitmentsDto>
{
   private const int MaxMonths = 120;

   public async Task<CommitmentsDto> Handle(GetCommitmentsQuery request, CancellationToken ct)
   {
      var today = dates.Today;
      var start = new DateTime(today.Year, today.Month, 1);
      var end = start.AddMonths(Math.Clamp(request.Months, 1, MaxMonths));
      if (request.From is { } from && request.To is { } to)
      {
         (start, end) = DateConvention.Months(from, to);
         if (DateConvention.MonthsBetween(start, end) > MaxMonths) end = start.AddMonths(MaxMonths);
      }

      var pending = await db.Entries.AsNoTracking()
         .Counted(counted)
         .Where(x => !x.Paid && x.DueDate >= start && x.DueDate < end)
         .Select(x => new { x.DueDate, x.Type, x.EntryValue, x.RecurrencyID })
         .ToListAsync(ct);
      var accounts = counted.Query;
      var running = await db.Recurrencies.AsNoTracking().Where(x => x.Count == 0 && accounts.Any(account => account.AccountID == x.AccountID))
         .Join(db.Patterns, x => x.PatternID, x => x.PatternID, (series, pattern) => new { series.RecurrencyID, series.EntryDate, series.Type, series.EntryValue, Kind = pattern.Type })
         .ToListAsync(ct);
      var openEnded = running.Select(x => x.RecurrencyID).ToHashSet();

      // A bill without end is scheduled only a few months ahead: past that, it is still to come.
      foreach (var series in running)
         for (var index = 1; ; index++)
         {
            var due = LedgerRules.Occurrence(series.EntryDate, (RecurrenceType)series.Type, index);
            if (due >= end) break;
            if (due >= start) pending.Add(new { DueDate = due, Type = series.Kind, series.EntryValue, RecurrencyID = (long?)series.RecurrencyID });
         }

      var months = DateConvention.EachMonth(start, end).Select(month =>
      {
         var rows = pending.Where(x => x.DueDate.Year == month.Year && x.DueDate.Month == month.Month).ToList();
         var expenses = rows.Where(x => x.Type == (short)EntryType.Expense).ToList();
         var income = rows.Where(x => x.Type == (short)EntryType.Income).Sum(x => x.EntryValue);
         var fixedBills = expenses.Where(x => x.RecurrencyID.HasValue && openEnded.Contains(x.RecurrencyID.Value)).Sum(x => x.EntryValue);
         var installments = expenses.Where(x => x.RecurrencyID.HasValue && !openEnded.Contains(x.RecurrencyID.Value)).Sum(x => x.EntryValue);
         var oneOff = expenses.Where(x => !x.RecurrencyID.HasValue).Sum(x => x.EntryValue);
         return new CommitmentMonthDto(month.Year, month.Month, income, installments, fixedBills, oneOff, income - installments - fixedBills - oneOff);
      }).ToList();

      return new CommitmentsDto(
         months, months.Sum(x => x.Income), months.Sum(x => x.Installments + x.Fixed + x.OneOff), months.Sum(x => x.Installments));
   }
}
