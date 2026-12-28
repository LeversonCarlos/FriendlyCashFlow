using CashFlow.Application.Abstractions;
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
/// <param name="Upcoming">Open entries due from today to the last day of the month, soonest first.</param>
/// <param name="History">The twelve months ending at the selected one.</param>
public sealed record DashboardDto(
   int Year, int Month,
   MonthFiguresDto Figures,
   decimal Balance, decimal Forecast,
   IReadOnlyList<AccountForecastDto> Accounts,
   IReadOnlyList<EntryDto> Overdue,
   IReadOnlyList<EntryDto> Upcoming,
   IReadOnlyList<MonthTotalsDto> History);

/// <param name="Income">Everything dated in the month, settled or still open. Transfers are never counted.</param>
/// <param name="Expense">Same, as a positive amount.</param>
/// <param name="PendingIncome">The part of <paramref name="Income"/> not received yet.</param>
/// <param name="PendingExpense">The part of <paramref name="Expense"/> not paid yet.</param>
public sealed record MonthFiguresDto(decimal Income, decimal Expense, decimal PendingIncome, decimal PendingExpense);

public sealed record AccountForecastDto(long Id, string Text, AccountType Type, decimal Balance, decimal Forecast);

internal sealed class GetDashboardHandler(IAppDbContext db, LedgerStatistics statistics, EntryMapper mapper, DateConvention dates)
   : IRequestHandler<GetDashboardQuery, DashboardDto>
{
   private const int HistoryMonths = 12;
   private const int MaxOverdue = 500;
   private const int MaxUpcoming = 200;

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
      var (overdue, upcoming) = await OpenEntriesAsync(today, end, ct);
      return new DashboardDto(
         start.Year, start.Month, figures, accounts.Sum(x => x.Balance), accounts.Sum(x => x.Forecast), accounts,
         await mapper.MapAsync(overdue, ct), await mapper.MapAsync(upcoming, ct), history);
   }

   private async Task<List<AccountForecastDto>> AccountsAsync(DateTime endOfMonth, CancellationToken ct)
   {
      var active = await db.Accounts.AsNoTracking().Where(x => x.Active).OrderBy(x => x.Type).ThenBy(x => x.Text).ToListAsync(ct);
      var now = await statistics.PositionsAsync(ct: ct);
      var atMonthEnd = await statistics.PositionsAsync(endOfMonth, ct);

      return [.. active.Select(account =>
      {
         var settled = now.GetValueOrDefault(account.AccountID).Paid;
         var open = atMonthEnd.GetValueOrDefault(account.AccountID);
         return new AccountForecastDto(account.AccountID, account.Text, account.Kind, settled, settled + open.Total - open.Paid);
      })];
   }

   private async Task<(List<Domain.Ledger.Entry> Overdue, List<Domain.Ledger.Entry> Upcoming)> OpenEntriesAsync(DateOnly today, DateTime endOfMonth, CancellationToken ct)
   {
      var from = today.ToDateTime(TimeOnly.MinValue);
      var open = db.Entries.AsNoTracking().Where(x => !x.Paid);
      var overdue = await open.Where(x => x.DueDate < from)
         .OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).Take(MaxOverdue).ToListAsync(ct);
      var upcoming = endOfMonth <= from
         ? []
         : await open.Where(x => x.DueDate >= from && x.DueDate < endOfMonth)
            .OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).Take(MaxUpcoming).ToListAsync(ct);
      return (overdue, upcoming);
   }
}
