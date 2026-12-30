using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Budgets;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Insights;

/// <summary>
/// The home screen: where the money is, where the month is heading and what is waiting to be settled.
/// Defaults to the current month.
/// </summary>
public sealed record GetDashboardQuery(int? Year = null, int? Month = null) : IQuery<DashboardDto>;

/// <param name="Balance">Settled balance of the active accounts, today.</param>
/// <param name="Forecast">That sum at the end of the month, counting everything still open up to its last day, overdue included.</param>
/// <param name="Overdue">Open entries due before today, of any month, oldest first.</param>
/// <param name="Upcoming">Open entries due from today through the next thirty days, soonest first.</param>
/// <param name="History">The twelve months ending at the selected one.</param>
/// <param name="Ahead">
/// The balance of the active accounts day by day, from today through the next thirty days, if everything
/// open is settled on the day it is due. What is overdue counts today.
/// </param>
/// <param name="Budget">The ceilings of the month against what was spent; absent while no ceiling is set.</param>
public sealed record DashboardDto(
   int Year, int Month,
   MonthFiguresDto Figures,
   decimal Balance, decimal Forecast,
   IReadOnlyList<AccountForecastDto> Accounts,
   IReadOnlyList<EntryDto> Overdue,
   IReadOnlyList<EntryDto> Upcoming,
   IReadOnlyList<MonthTotalsDto> History,
   IReadOnlyList<DayBalanceDto> Ahead,
   DashboardBudgetDto? Budget);

public sealed record DayBalanceDto(DateOnly Date, decimal Balance);

/// <param name="Over">The categories that went past their ceiling, the largest excess first.</param>
public sealed record DashboardBudgetDto(decimal Budget, decimal Spent, decimal Ratio, IReadOnlyList<BudgetOverDto> Over);

public sealed record BudgetOverDto(long CategoryId, string Text, decimal Budget, decimal Spent);

/// <param name="Income">Everything dated in the month, settled or still open. Transfers are never counted.</param>
/// <param name="Expense">Same, as a positive amount.</param>
/// <param name="PendingIncome">The part of <paramref name="Income"/> not received yet.</param>
/// <param name="PendingExpense">The part of <paramref name="Expense"/> not paid yet.</param>
public sealed record MonthFiguresDto(decimal Income, decimal Expense, decimal PendingIncome, decimal PendingExpense);

public sealed record AccountForecastDto(long Id, string Text, AccountType Type, decimal Balance, decimal Forecast);

internal sealed class GetDashboardHandler(
   IAppDbContext db, LedgerStatistics statistics, BudgetCalculator budgets, EntryMapper mapper, DateConvention dates, CountedAccounts counted)
   : IRequestHandler<GetDashboardQuery, DashboardDto>
{
   private const int HistoryMonths = 12;
   private const int DaysAhead = 30;
   private const int MaxOverdue = 500;
   private const int MaxUpcoming = 200;
   private const int MaxOverBudget = 5;

   public async Task<DashboardDto> Handle(GetDashboardQuery request, CancellationToken ct)
   {
      var today = dates.Today;
      var (start, end) = DateConvention.Month(request.Year ?? today.Year, request.Month ?? today.Month);

      var totals = await statistics.ByMonthAndCategoryAsync(start.AddMonths(1 - HistoryMonths), end, ct);
      var history = DateConvention.EachMonth(start.AddMonths(1 - HistoryMonths), end).Select(month => GetMonthInsightsHandler.MonthTotals(totals, month)).ToList();
      var ofMonth = totals.Where(x => x.Month == start).ToList();
      var figures = new MonthFiguresDto(
         history[^1].Income, history[^1].Expense,
         ofMonth.Where(x => x.Type == EntryType.Income).Sum(x => x.Pending),
         ofMonth.Where(x => x.Type == EntryType.Expense).Sum(x => x.Pending));

      var accounts = await AccountsAsync(end, ct);
      var balance = accounts.Sum(x => x.Balance);
      var (overdue, upcoming) = await OpenEntriesAsync(today, ct);
      return new DashboardDto(
         start.Year, start.Month, figures, balance, accounts.Sum(x => x.Forecast), accounts,
         await mapper.MapAsync(overdue, ct), await mapper.MapAsync(upcoming, ct), history,
         await AheadAsync(today, balance, [.. accounts.Select(x => x.Id)], ct),
         await BudgetAsync(start, ct));
   }

   /// <summary>Walks the balance from today to the end of the window, adding each day what falls due on it.</summary>
   private async Task<List<DayBalanceDto>> AheadAsync(DateOnly today, decimal balance, long[] accountIds, CancellationToken ct)
   {
      var from = today.ToDateTime(TimeOnly.MinValue);
      var until = from.AddDays(DaysAhead + 1);
      var owners = accountIds.Cast<long?>().ToArray();
      var due = await db.Entries.AsNoTracking()
         .Where(x => !x.Paid && x.DueDate < until && owners.Contains(x.AccountID))
         .GroupBy(x => new { x.DueDate, x.Type })
         .Select(g => new { g.Key.DueDate, g.Key.Type, Total = g.Sum(x => x.EntryValue) })
         .ToListAsync(ct);
      var byDay = due
         .GroupBy(x => x.DueDate < from ? from : x.DueDate.Date)
         .ToDictionary(g => g.Key, g => g.Sum(x => x.Type == (short)EntryType.Income ? x.Total : -x.Total));

      var days = new List<DayBalanceDto>(DaysAhead + 1);
      for (var day = from; day < until; day = day.AddDays(1))
      {
         balance += byDay.GetValueOrDefault(day);
         days.Add(new DayBalanceDto(DateOnly.FromDateTime(day), balance));
      }
      return days;
   }

   private async Task<DashboardBudgetDto?> BudgetAsync(DateTime month, CancellationToken ct)
   {
      var budget = await budgets.ComputeAsync(month.Year, month.Month, ct);
      if (budget.Budget <= 0) return null;
      var over = budget.Lines
         .Where(x => x.Type == EntryType.Expense && x.Budget > 0 && x.Spent > x.Budget)
         .OrderByDescending(x => x.Spent - x.Budget)
         .Take(MaxOverBudget)
         .Select(x => new BudgetOverDto(x.CategoryId, x.CategoryText, x.Budget, x.Spent))
         .ToList();
      return new DashboardBudgetDto(budget.Budget, budget.Spent, budget.Ratio, over);
   }

   private async Task<List<AccountForecastDto>> AccountsAsync(DateTime endOfMonth, CancellationToken ct)
   {
      var active = await counted.Query.AsNoTracking().OrderBy(x => x.Type).ThenBy(x => x.Text).ToListAsync(ct);
      var now = await statistics.PositionsAsync(ct: ct);
      var atMonthEnd = await statistics.PositionsAsync(endOfMonth, ct);

      return [.. active.Select(account =>
      {
         var settled = now.GetValueOrDefault(account.AccountID).Paid;
         var open = atMonthEnd.GetValueOrDefault(account.AccountID);
         return new AccountForecastDto(account.AccountID, account.Text, account.Kind, settled, settled + open.Total - open.Paid);
      })];
   }

   private async Task<(List<Domain.Ledger.Entry> Overdue, List<Domain.Ledger.Entry> Upcoming)> OpenEntriesAsync(DateOnly today, CancellationToken ct)
   {
      var from = today.ToDateTime(TimeOnly.MinValue);
      var until = from.AddDays(DaysAhead + 1);
      var open = db.Entries.AsNoTracking().Counted(counted).Where(x => !x.Paid);
      var overdue = await open.Where(x => x.DueDate < from)
         .OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).Take(MaxOverdue).ToListAsync(ct);
      var upcoming = await open.Where(x => x.DueDate >= from && x.DueDate < until)
         .OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).Take(MaxUpcoming).ToListAsync(ct);
      return (overdue, upcoming);
   }
}
