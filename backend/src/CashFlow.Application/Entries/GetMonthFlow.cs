using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>The statement of a month: every entry in order, with the running balance after each one.</summary>
/// <param name="AccountId">One account; when omitted, all active accounts together.</param>
public sealed record GetMonthFlowQuery(int Year, int Month, long? AccountId = null) : IQuery<MonthFlowDto>;

/// <param name="OpeningBalance">Paid balance carried from the previous months.</param>
/// <param name="OpeningPending">Unpaid entries of previous months that are still open (overdue).</param>
/// <param name="Expense">Expenses of the month, as a positive amount.</param>
/// <param name="ClosingBalance">Paid balance at the end of the month.</param>
/// <param name="ProjectedBalance">Balance at the end of the month if everything pending is settled.</param>
public sealed record MonthFlowDto(
   int Year, int Month, long? AccountId,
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
      var singleAccount = request.AccountId is > 0;
      var accountIds = await AccountsInScopeAsync(request.AccountId, ct);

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

      // With every account on screen a transfer is neutral; inside one account it is real money in or out.
      var counted = singleAccount ? ordered : [.. ordered.Where(x => x.TransferId is null)];
      return new MonthFlowDto(
         request.Year, request.Month, singleAccount ? request.AccountId : null,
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

   private async Task<long[]> AccountsInScopeAsync(long? accountId, CancellationToken ct)
   {
      if (accountId is not > 0) return await db.Accounts.Where(x => x.Active).Select(x => x.AccountID).ToArrayAsync(ct);
      if (!(await lookups.AccountsAsync(ct)).ContainsKey(accountId.Value)) throw Errors.NotFound("Conta");
      return [accountId.Value];
   }
}
