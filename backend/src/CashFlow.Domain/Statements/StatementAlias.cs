using CashFlow.Domain.Common;

namespace CashFlow.Domain.Statements;

public class StatementAlias : ITenantOwned
{
   public const int KeyMaxLength = 200;

   private StatementAlias() { }

   public long StatementAliasID { get; private set; }
   public string ResourceID { get; private set; } = default!;

   public string Key { get; private set; } = default!;
   public short Type { get; private set; }
   public string Text { get; private set; } = default!;
   public long? CategoryID { get; private set; }
   public int Uses { get; private set; }
   public DateTime UpdatedAt { get; private set; }

   /// <summary>Null when learned before amounts were kept.</summary>
   public decimal? LowestValue { get; private set; }
   public decimal? HighestValue { get; private set; }

   public WeekDays Days { get; private set; }

   public static StatementAlias Learn(string resourceId, string key, EntryType type, string text) =>
      new() { ResourceID = resourceId, Key = key.Length > KeyMaxLength ? key[..KeyMaxLength] : key, Type = (short)type, Text = text };

   public void Confirm(string text, long? categoryId, decimal value, DateOnly? date)
   {
      Text = text;
      CategoryID = categoryId;
      LowestValue = LowestValue is { } low && low < value ? low : value;
      HighestValue = HighestValue is { } high && high > value ? high : value;
      if (date is { } day) Days |= day.WeekDay();
      Uses++;
      UpdatedAt = DateTime.UtcNow;
   }
}
