using CashFlow.Domain;
using CashFlow.Domain.Ledger;

namespace CashFlow.Application.Accounts;

/// <param name="Balance">Sum of everything already paid or received on the account.</param>
/// <param name="Pending">Sum of what is still to be paid or received.</param>
public sealed record AccountDto(
   long Id, string Text, AccountType Type, bool Active, short? ClosingDay, short? DueDay,
   decimal Balance, decimal Pending, int EntryCount)
{
   internal static AccountDto From(Account account, decimal balance = 0, decimal pending = 0, int entryCount = 0) => new(
      account.AccountID, account.Text, account.Kind, account.Active, account.ClosingDay, account.DueDay, balance, pending, entryCount);
}

/// <param name="ClosingDay">Credit cards only: day of the month the invoice closes.</param>
/// <param name="DueDay">Credit cards only (required): day of the month the invoice is due.</param>
public sealed record AccountInput(string Text, AccountType Type, bool Active = true, short? ClosingDay = null, short? DueDay = null);
