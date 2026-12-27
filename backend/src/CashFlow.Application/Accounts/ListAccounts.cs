using CashFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Accounts;

public sealed record ListAccountsQuery(bool IncludeInactive = true) : IQuery<IReadOnlyList<AccountDto>>;

internal sealed class ListAccountsHandler(IAppDbContext db) : IRequestHandler<ListAccountsQuery, IReadOnlyList<AccountDto>>
{
   public async Task<IReadOnlyList<AccountDto>> Handle(ListAccountsQuery request, CancellationToken ct)
   {
      var accounts = await db.Accounts.AsNoTracking()
         .Where(x => request.IncludeInactive || x.Active)
         .OrderByDescending(x => x.Active).ThenBy(x => x.Type).ThenBy(x => x.Text)
         .ToListAsync(ct);
      var balances = await db.Balances.AsNoTracking()
         .GroupBy(x => x.AccountID)
         .Select(g => new { AccountID = g.Key, Total = g.Sum(x => x.TotalValue), Paid = g.Sum(x => x.PaidValue) })
         .ToDictionaryAsync(x => x.AccountID, ct);
      var entryCounts = await db.Entries.AsNoTracking()
         .Where(x => x.AccountID != null)
         .GroupBy(x => x.AccountID!.Value)
         .Select(g => new { AccountID = g.Key, Count = g.Count() })
         .ToDictionaryAsync(x => x.AccountID, x => x.Count, ct);

      return [.. accounts.Select(account =>
      {
         var balance = balances.GetValueOrDefault(account.AccountID);
         var paid = balance?.Paid ?? 0m;
         return AccountDto.From(account, paid, (balance?.Total ?? 0m) - paid, entryCounts.GetValueOrDefault(account.AccountID));
      })];
   }
}
