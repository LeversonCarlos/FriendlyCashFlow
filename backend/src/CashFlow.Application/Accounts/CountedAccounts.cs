using CashFlow.Application.Abstractions;
using CashFlow.Domain.Ledger;

namespace CashFlow.Application.Accounts;

/// <summary>
/// The accounts the figures of a reading count: the ones in use. A reading that asks for it
/// (<c>includeInactive=true</c>) counts the ones taken out of use as well, for that reading alone:
/// they stay out of use and still take no new entry.
/// </summary>
public sealed class CountedAccounts(IAppDbContext db)
{
   public const string Parameter = "includeInactive";

   public bool IncludeInactive { get; private set; }

   public void WithInactive() => IncludeInactive = true;

   public IQueryable<Account> Query => IncludeInactive ? db.Accounts : db.Accounts.Where(x => x.Active);

   public bool Counts(Account account) => IncludeInactive || account.Active;
}
