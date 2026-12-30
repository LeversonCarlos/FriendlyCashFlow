using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// The statement of a month: every entry in order, with the running balance after each one. An
/// account taken out of use receives nothing new, but what it holds is still listed and still is
/// income or expense of its month; only the balance leaves it out, as the home screen and the reports do.
/// </summary>
/// <param name="AccountIds">The accounts to look at together; when omitted, every account.</param>
public sealed record GetMonthFlowQuery(int Year, int Month, IReadOnlyList<long>? AccountIds = null) : IQuery<MonthFlowDto>;

/// <summary>The same statement for any period between two days, both included.</summary>
public sealed record GetPeriodFlowQuery(DateOnly From, DateOnly To, IReadOnlyList<long>? AccountIds = null) : IQuery<MonthFlowDto>;

/// <param name="Year">The year the statement starts in.</param>
/// <param name="Month">The month the statement starts in.</param>
/// <param name="From">First day of the statement.</param>
/// <param name="To">Last day of the statement.</param>
/// <param name="AccountId">Present when exactly one account was asked for.</param>
/// <param name="AccountIds">The accounts asked for; empty means every account, with the balances of the ones in use.</param>
/// <param name="OpeningBalance">Paid balance carried from before the statement.</param>
/// <param name="OpeningPending">Unpaid entries from before the statement that are still open (overdue).</param>
/// <param name="Expense">Expenses of the statement, as a positive amount.</param>
/// <param name="ClosingBalance">Paid balance at the end of the statement.</param>
/// <param name="ProjectedBalance">Balance at the end of the statement if everything pending is settled.</param>
public sealed record MonthFlowDto(
   int Year, int Month, DateOnly From, DateOnly To, long? AccountId, IReadOnlyList<long> AccountIds,
   decimal OpeningBalance, decimal OpeningPending,
   decimal Income, decimal Expense, decimal PendingIncome, decimal PendingExpense,
   decimal ClosingBalance, decimal ProjectedBalance,
   IReadOnlyList<EntryDto> Entries);

internal sealed class GetMonthFlowHandler(IAppDbContext db, EntryMapper mapper, Lookups lookups, CountedAccounts counted)
   : IRequestHandler<GetMonthFlowQuery, MonthFlowDto>, IRequestHandler<GetPeriodFlowQuery, MonthFlowDto>
{
   public Task<MonthFlowDto> Handle(GetMonthFlowQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Month(request.Year, request.Month);
      return ReadAsync(start, end, request.AccountIds, ct);
   }

   public Task<MonthFlowDto> Handle(GetPeriodFlowQuery request, CancellationToken ct)
   {
      var (from, to) = request.To < request.From ? (request.To, request.From) : (request.From, request.To);
      // The same limits as a period of months, so no date can ask for more than the ledger may hold.
      DateConvention.Months(from, to);
      return ReadAsync(from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue), request.AccountIds, ct);
   }

   /// <param name="start">First instant of the statement.</param>
   /// <param name="end">First instant after the statement.</param>
   private async Task<MonthFlowDto> ReadAsync(DateTime start, DateTime end, IReadOnlyList<long>? asked, CancellationToken ct)
   {
      var selected = (asked ?? []).Where(x => x > 0).Distinct().ToArray();
      // The accounts whose money the balances count.
      var accountIds = await AccountsInScopeAsync(selected, ct);

      // The balances are kept by month: they give what there was when the month of the first day
      // began, and the days of that month before the statement are added from the entries.
      var monthStart = new DateTime(start.Year, start.Month, 1);
      var opening = await db.Balances
         .Where(x => accountIds.Contains(x.AccountID) && x.Date < monthStart)
         .GroupBy(x => 1)
         .Select(g => new { Total = g.Sum(x => x.TotalValue), Paid = g.Sum(x => x.PaidValue) })
         .FirstOrDefaultAsync(ct);
      var openingPaid = opening?.Paid ?? 0m;
      var openingTotal = opening?.Total ?? 0m;
      if (start > monthStart)
      {
         var earlier = await db.Entries.AsNoTracking()
            .Where(x => x.AccountID != null && accountIds.Contains(x.AccountID.Value))
            .Between(monthStart, start)
            .ToListAsync(ct);
         openingTotal += earlier.Sum(x => x.SignedValue);
         openingPaid += earlier.Where(x => x.Paid).Sum(x => x.SignedValue);
      }

      var listed = db.Entries.AsNoTracking().Where(x => x.AccountID != null);
      if (selected.Length > 0) listed = listed.Where(x => accountIds.Contains(x.AccountID!.Value));
      var entries = await listed.Between(start, end).ToListAsync(ct);
      var ordered = await mapper.MapAsync(entries.OrderBy(x => x.SearchDate.Date).ThenBy(x => x.Sorting), ct);

      decimal total = openingTotal, paid = openingPaid;
      var balanced = accountIds.ToHashSet();
      var statement = new List<EntryDto>(ordered.Count);
      foreach (var entry in ordered)
      {
         if (entry.AccountId is { } account && balanced.Contains(account))
         {
            total += entry.SignedValue;
            if (entry.Paid) paid += entry.SignedValue;
         }
         statement.Add(entry with { Balance = total, PaidBalance = paid });
      }

      // A transfer between accounts on screen is neutral; one that crosses the selection is real money in or out.
      var neutral = selected.Length == 0
         ? ordered.Where(x => x.TransferId is not null).Select(x => x.TransferId!).ToHashSet()
         : ordered.Where(x => x.TransferId is not null).GroupBy(x => x.TransferId!).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
      // An account taken out of use keeps its lines on the statement and stays out of every figure of it.
      var counted = ordered
         .Where(x => x.AccountId is { } account && balanced.Contains(account))
         .Where(x => x.TransferId is null || !neutral.Contains(x.TransferId))
         .ToList();
      return new MonthFlowDto(
         start.Year, start.Month, DateOnly.FromDateTime(start), DateOnly.FromDateTime(end.AddDays(-1)),
         selected.Length == 1 ? selected[0] : null, selected,
         OpeningBalance: openingPaid,
         OpeningPending: openingTotal - openingPaid,
         Income: counted.Where(x => x.SignedValue > 0).Sum(x => x.SignedValue),
         Expense: -counted.Where(x => x.SignedValue < 0).Sum(x => x.SignedValue),
         PendingIncome: counted.Where(x => !x.Paid && x.SignedValue > 0).Sum(x => x.SignedValue),
         PendingExpense: -counted.Where(x => !x.Paid && x.SignedValue < 0).Sum(x => x.SignedValue),
         ClosingBalance: paid,
         ProjectedBalance: total,
         Entries: statement);
   }

   private async Task<long[]> AccountsInScopeAsync(long[] selected, CancellationToken ct)
   {
      if (selected.Length == 0) return await counted.Query.Select(x => x.AccountID).ToArrayAsync(ct);
      var known = await lookups.AccountsAsync(ct);
      if (selected.Any(x => !known.ContainsKey(x))) throw Errors.NotFound("Conta");
      return selected;
   }
}
