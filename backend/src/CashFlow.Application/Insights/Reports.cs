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
public sealed record CashflowReportDto(
   IReadOnlyList<CashflowMonthDto> Months,
   decimal Income, decimal Expense, decimal Net,
   decimal AverageIncome, decimal AverageExpense, decimal OpeningBalance);

internal sealed class GetCashflowReportHandler(IAppDbContext db, LedgerStatistics statistics, Lookups lookups, CountedAccounts counted) : IRequestHandler<GetCashflowReportQuery, CashflowReportDto>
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
      return new CashflowReportDto(
         months, income, expense, income - expense,
         Math.Round(income / months.Count, 2), Math.Round(expense / months.Count, 2), opening);
   }
}

// ---------------------------------------------------------------------------------------------
// Categories: where the money goes (or comes from), one level of the tree at a time
// ---------------------------------------------------------------------------------------------

/// <param name="ParentId">Shows the subcategories of this category; the top level when omitted.</param>
public sealed record GetCategoryReportQuery(DateOnly From, DateOnly To, EntryType Type = EntryType.Expense, long? ParentId = null)
   : IQuery<CategoryReportDto>;

/// <param name="Share">Part of the total, from 0 to 1.</param>
/// <param name="CumulativeShare">Share accumulated from the largest item down (Pareto).</param>
/// <param name="Monthly">One amount per month of the report, in order.</param>
/// <param name="HasChildren">The item can be opened to see its subcategories.</param>
public sealed record CategoryReportItemDto(
   long? CategoryId, string Text, bool HasChildren, decimal Total, decimal Share, decimal CumulativeShare,
   decimal MonthlyAverage, IReadOnlyList<decimal> Monthly);

public sealed record ReportMonthDto(int Year, int Month);

public sealed record CategoryReportDto(
   EntryType Type, long? ParentId, string? ParentText, decimal Total,
   IReadOnlyList<ReportMonthDto> Months, IReadOnlyList<CategoryReportItemDto> Items);

internal sealed class GetCategoryReportHandler(LedgerStatistics statistics, Lookups lookups) : IRequestHandler<GetCategoryReportQuery, CategoryReportDto>
{
   public async Task<CategoryReportDto> Handle(GetCategoryReportQuery request, CancellationToken ct)
   {
      var type = request.Type == EntryType.Income ? EntryType.Income : EntryType.Expense;
      var (start, end) = DateConvention.Months(request.From, request.To);
      var categories = await lookups.CategoriesAsync(ct);
      Category? parent = null;
      if (request.ParentId is > 0 && !categories.TryGetValue(request.ParentId.Value, out parent)) throw Errors.NotFound("Categoria");

      var rollup = new CategoryRollup(categories);
      var months = DateConvention.EachMonth(start, end).ToList();
      var parents = categories.Values.Where(x => x.ParentID.HasValue).Select(x => x.ParentID!.Value).ToHashSet();
      var totals = (await statistics.ByMonthAndCategoryAsync(start, end, ct)).Where(x => x.Type == type);

      // Below a parent, entries recorded directly on it form an item of their own; at the top, so do the uncategorised ones.
      var branches = totals
         .Select(x => (Total: x, Branch: rollup.BranchUnder(parent?.CategoryID, x.CategoryId)))
         .Where(x => parent is null || x.Branch.HasValue)
         .GroupBy(x => x.Branch)
         .Select(g => (
            CategoryId: g.Key,
            Monthly: months.Select(month => g.Where(x => x.Total.Month == month).Sum(x => x.Total.Total)).ToList()))
         .Select(x => (x.CategoryId, x.Monthly, Total: x.Monthly.Sum()))
         .OrderByDescending(x => x.Total)
         .ToList();

      var grandTotal = branches.Sum(x => x.Total);
      var cumulative = 0m;
      var items = new List<CategoryReportItemDto>(branches.Count);
      foreach (var branch in branches)
      {
         cumulative += branch.Total;
         var isParentItself = parent is not null && branch.CategoryId == parent.CategoryID;
         items.Add(new CategoryReportItemDto(
            branch.CategoryId,
            branch.CategoryId is null ? Loc.T("Sem categoria")
               : isParentItself ? Loc.T("{0} (direto)", parent!.Text)
               : categories.GetValueOrDefault(branch.CategoryId.Value)?.Text ?? "?",
            !isParentItself && branch.CategoryId.HasValue && parents.Contains(branch.CategoryId.Value),
            branch.Total,
            grandTotal > 0 ? Math.Round(branch.Total / grandTotal, 4) : 0,
            grandTotal > 0 ? Math.Round(cumulative / grandTotal, 4) : 0,
            Math.Round(branch.Total / months.Count, 2),
            branch.Monthly));
      }

      return new CategoryReportDto(type, parent?.CategoryID, parent?.HierarchyText, grandTotal,
         [.. months.Select(x => new ReportMonthDto(x.Year, x.Month))], items);
   }
}

// ---------------------------------------------------------------------------------------------
// Net worth: what the accounts held at the end of each month
// ---------------------------------------------------------------------------------------------

public sealed record GetNetWorthReportQuery(DateOnly From, DateOnly To) : IQuery<NetWorthReportDto>;

/// <param name="Balance">Settled balance of the accounts in use at the end of the month.</param>
/// <param name="Projected">Balance counting what was still pending.</param>
/// <param name="Income">What came into those accounts in the month, settled, transfers left out: with <paramref name="Expense"/>, why the balance moved.</param>
/// <param name="Expense">What left those accounts in the month, settled, transfers left out.</param>
public sealed record NetWorthMonthDto(
   int Year, int Month, decimal Balance, decimal Projected, IReadOnlyList<AccountTypeBalanceDto> ByType,
   decimal Income = 0, decimal Expense = 0);

public sealed record AccountTypeBalanceDto(AccountType Type, decimal Balance);

public sealed record NetWorthReportDto(IReadOnlyList<NetWorthMonthDto> Months, decimal Change);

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
      if (months.Count == 0) return new NetWorthReportDto(months, 0);

      // The balance alone says where the money got to. What came in and went out says why.
      var owners = inUse.Cast<long?>().ToArray();
      var moved = (await db.Entries.AsNoTracking()
            .WithoutTransfers()
            .Between(start, end)
            .Where(x => x.Paid && owners.Contains(x.AccountID))
            .GroupBy(x => new { x.SearchDate.Year, x.SearchDate.Month, x.Type })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Type, Total = g.Sum(x => x.EntryValue) })
            .ToListAsync(ct))
         .ToDictionary(x => (x.Year, x.Month, x.Type), x => x.Total);

      for (var i = 0; i < months.Count; i++)
      {
         var month = months[i];
         months[i] = month with
         {
            Income = moved.GetValueOrDefault((month.Year, month.Month, (short)EntryType.Income)),
            Expense = moved.GetValueOrDefault((month.Year, month.Month, (short)EntryType.Expense))
         };
      }
      return new NetWorthReportDto(months, months[^1].Balance - months[0].Balance);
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
