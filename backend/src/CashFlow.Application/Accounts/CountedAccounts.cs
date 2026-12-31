using CashFlow.Application.Abstractions;
using CashFlow.Domain.Ledger;

namespace CashFlow.Application.Accounts;

public sealed class CountedAccounts(IAppDbContext db)
{
   public const string Parameter = "includeInactive";

   public bool IncludeInactive { get; private set; }

   public void WithInactive() => IncludeInactive = true;

   public IQueryable<Account> Query => IncludeInactive ? db.Accounts : db.Accounts.Where(x => x.Active);

   public bool Counts(Account account) => IncludeInactive || account.Active;
}
