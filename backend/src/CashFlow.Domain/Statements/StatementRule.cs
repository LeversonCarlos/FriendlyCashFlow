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

/// <summary>
/// What a person decided a statement description means, for some amounts and days: "DOCEIRA" up to 55,27
/// is "Pãezinhos". While a description has rules, they answer for it in place of what was learned.
/// </summary>
public class StatementRule : ITenantOwned
{
   private StatementRule() { }

   public long StatementRuleID { get; private set; }
   public string ResourceID { get; private set; } = default!;

   /// <summary>The statement description, normalised as in <see cref="StatementAlias.Key"/>.</summary>
   public string Key { get; private set; } = default!;
   public short Type { get; private set; }

   /// <summary>From this amount on; any when null.</summary>
   public decimal? MinValue { get; private set; }

   /// <summary>Up to this amount, included; any when null.</summary>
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
