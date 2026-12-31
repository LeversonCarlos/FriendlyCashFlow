using CashFlow.Domain.Common;

namespace CashFlow.Domain.Statements;

/// <summary>
/// The account that the purchases of a card go to, by the last four digits a statement prints beside them.
/// Learned when a statement is applied: one invoice may have several cards, and each may have an account of its own.
/// </summary>
public class StatementCard : ITenantOwned
{
   public const int EndingLength = 4;

   private StatementCard() { }

   public string ResourceID { get; private set; } = default!;
   public string Ending { get; private set; } = default!;
   public long AccountID { get; private set; }

   public static StatementCard Of(string resourceId, string ending, long accountId) =>
      new() { ResourceID = resourceId, Ending = ending, AccountID = accountId };

   public void MoveTo(long accountId) => AccountID = accountId;

   public static bool IsEnding(string? text) => text?.Length == EndingLength && text.All(char.IsAsciiDigit);
}
