using CashFlow.Domain.Common;

namespace CashFlow.Domain.Statements;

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
