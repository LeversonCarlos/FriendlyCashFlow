using CashFlow.Domain;
using CashFlow.Domain.Ledger;

namespace CashFlow.Application.Accounts;

public sealed record AccountDto(
   long Id, string Text, AccountType Type, bool Active, short? ClosingDay, short? DueDay,
   decimal Balance, decimal Pending, int EntryCount)
{
   internal static AccountDto From(Account account, decimal balance = 0, decimal pending = 0, int entryCount = 0) => new(
      account.AccountID, account.Text, account.Kind, account.Active, account.ClosingDay, account.DueDay, balance, pending, entryCount);
}

public sealed record AccountInput(string Text, AccountType Type, bool Active = true, short? ClosingDay = null, short? DueDay = null);
