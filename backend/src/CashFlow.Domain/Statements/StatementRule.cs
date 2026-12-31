using CashFlow.Domain.Common;

namespace CashFlow.Domain.Statements;

[Flags]
public enum WeekDays : byte
{
   None = 0,
   Sunday = 1,
   Monday = 2,
   Tuesday = 4,
   Wednesday = 8,
   Thursday = 16,
   Friday = 32,
   Saturday = 64,
   Workdays = Monday | Tuesday | Wednesday | Thursday | Friday,
   Weekend = Saturday | Sunday,
   All = Workdays | Weekend
}

public static class WeekDaysOfDates
{
   public static WeekDays WeekDay(this DateOnly date) => (WeekDays)(1 << (int)date.DayOfWeek);
}

public class StatementRule : ITenantOwned
{
   private StatementRule() { }

   public long StatementRuleID { get; private set; }
   public string ResourceID { get; private set; } = default!;

   public string Key { get; private set; } = default!;
   public short Type { get; private set; }

   public decimal? MinValue { get; private set; }

   public decimal? MaxValue { get; private set; }
   public WeekDays Days { get; private set; }
   public string Text { get; private set; } = default!;
   public long? CategoryID { get; private set; }

   public static StatementRule Of(string resourceId, string key, EntryType type, decimal? minValue, decimal? maxValue, WeekDays days, string text, long? categoryId) =>
      new()
      {
         ResourceID = resourceId,
         Key = key,
         Type = (short)type,
         MinValue = minValue,
         MaxValue = maxValue,
         Days = days,
         Text = Require.Text(text, "text", Ledger.Entry.TextMaxLength),
         CategoryID = categoryId
      };
}
