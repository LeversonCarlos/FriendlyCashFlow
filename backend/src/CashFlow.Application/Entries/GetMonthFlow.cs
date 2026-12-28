using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>The statement of a month: every entry in order, with the running balance after each one.</summary>
/// <param name="AccountIds">The accounts to look at together; when omitted, all active accounts.</param>
public sealed record GetMonthFlowQuery(int Year, int Month, IReadOnlyList<long>? AccountIds = null) : IQuery<MonthFlowDto>;

/// <param name="AccountId">Present when exactly one account was asked for.</param>
/// <param name="AccountIds">The accounts asked for; empty means all active accounts.</param>
/// <param name="OpeningBalance">Paid balance carried from the previous months.</param>
/// <param name="OpeningPending">Unpaid entries of previous months that are still open (overdue).</param>
/// <param name="Expense">Expenses of the month, as a positive amount.</param>
/// <param name="ClosingBalance">Paid balance at the end of the month.</param>
/// <param name="ProjectedBalance">Balance at the end of the month if everything pending is settled.</param>
public sealed record MonthFlowDto(
   int Year, int Month, long? AccountId, IReadOnlyList<long> AccountIds,
   decimal OpeningBalance, decimal OpeningPending,
   decimal Income, decimal Expense, decimal PendingIncome, decimal PendingExpense,
   decimal ClosingBalance, decimal ProjectedBalance,
   IReadOnlyList<EntryDto> Entries);

internal sealed class GetMonthFlowHandler(IAppDbContext db, EntryMapper mapper, Lookups lookups)
   : IRequestHandler<GetMonthFlowQuery, MonthFlowDto>
{
   public async Task<MonthFlowDto> Handle(GetMonthFlowQuery request, CancellationToken ct)
   {
      var (start, end) = DateConvention.Month(request.Year, request.Month);
      var selected = (request.AccountIds ?? []).Where(x => x > 0).Distinct().ToArray();
      var accountIds = await AccountsInScopeAsync(selected, ct);

      var opening = await db.Balances
         .Where(x => accountIds.Contains(x.AccountID) && x.Date < start)
         .GroupBy(x => 1)
         .Select(g => new { Total = g.Sum(x => x.TotalValue), Paid = g.Sum(x => x.PaidValue) })
         .FirstOrDefaultAsync(ct);
      var openingPaid = opening?.Paid ?? 0m;
      var openingTotal = opening?.Total ?? 0m;

      var entries = await db.Entries.AsNoTracking()
         .Where(x => x.AccountID != null && accountIds.Contains(x.AccountID.Value))
         .Between(start, end)
         .ToListAsync(ct);
      var ordered = await mapper.MapAsync(entries.OrderBy(x => x.SearchDate.Date).ThenBy(x => x.Sorting), ct);

      decimal total = openingTotal, paid = openingPaid;
      var statement = new List<EntryDto>(ordered.Count);
      foreach (var entry in ordered)
      {
         total += entry.SignedValue;
         if (entry.Paid) paid += entry.SignedValue;
         statement.Add(entry with { Balance = total, PaidBalance = paid });
      }

      // A transfer between accounts on screen is neutral; one that crosses the selection is real money in or out.
      var neutral = selected.Length == 0
         ? ordered.Where(x => x.TransferId is not null).Select(x => x.TransferId!).ToHashSet()
         : ordered.Where(x => x.TransferId is not null).GroupBy(x => x.TransferId!).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
      var counted = ordered.Where(x => x.TransferId is null || !neutral.Contains(x.TransferId)).ToList();
      return new MonthFlowDto(
         request.Year, request.Month, selected.Length == 1 ? selected[0] : null, selected,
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
      if (selected.Length == 0) return await db.Accounts.Where(x => x.Active).Select(x => x.AccountID).ToArrayAsync(ct);
      var known = await lookups.AccountsAsync(ct);
      if (selected.Any(x => !known.ContainsKey(x))) throw Errors.NotFound("Conta");
      return selected;
   }
}
