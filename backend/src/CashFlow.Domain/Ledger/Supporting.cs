using CashFlow.Domain.Common;

namespace CashFlow.Domain.Ledger;

public class Pattern : LegacyEntity, ITenantOwned
{
   private Pattern() { }

   public long PatternID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public short Type { get; private set; }
   public long CategoryID { get; private set; }
   public Category? Category { get; private set; }
   public string Text { get; private set; } = default!;
   public short Count { get; private set; }

   public static Pattern Remember(string resourceId, EntryType type, long categoryId, string text) =>
      new() { ResourceID = resourceId, Type = (short)type, CategoryID = categoryId, Text = text };

   public void UsedBy(int entries) => Count = (short)Math.Clamp(entries, 0, short.MaxValue);
}

public class Recurrency : LegacyEntity, ITenantOwned
{
   public const int MaxOccurrences = 360;

   private Recurrency() { }

   public long RecurrencyID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public long PatternID { get; private set; }
   public long AccountID { get; private set; }
   public decimal EntryValue { get; private set; }

   public DateTime EntryDate { get; private set; }
   public short Type { get; private set; }

   /// <summary>Zero for a series without an end.</summary>
   public int Count { get; private set; }
   public DateTime InitialDate { get; private set; }
   public DateTime? LastDate { get; private set; }

   public RecurrenceType Frequency => (RecurrenceType)Type;
   public bool IsOpenEnded => Count == 0;

   public static Recurrency Start(string resourceId, long patternId, long accountId, decimal value, RecurrenceType frequency, int count, DateTime first, DateTime last)
   {
      if (frequency is < RecurrenceType.Weekly or > RecurrenceType.Yearly)
         throw new DomainException("Frequência inválida.") { Field = "recurrence.type" };
      return new Recurrency
      {
         ResourceID = resourceId, PatternID = patternId, AccountID = accountId, EntryValue = value,
         Type = (short)frequency, Count = Occurrences(count, "recurrence.count"), InitialDate = first, EntryDate = last
      };
   }

   public void Reprice(decimal value) => EntryValue = Require.Amount(value, "value");

   public void Resize(int count) => Count = Occurrences(count, "count");

   private static int Occurrences(int count, string field) => count is < 0 or 1 or > MaxOccurrences
      ? throw new DomainException("A quantidade de repetições deve ser 0 (sem fim) ou entre 2 e {0}.", MaxOccurrences) { Field = field }
      : count;

   public void Retarget(long? patternId, long accountId, decimal value)
   {
      if (patternId.HasValue) PatternID = patternId.Value;
      AccountID = accountId;
      EntryValue = value;
   }

   public void ScheduledUntil(DateTime lastDueDate) => EntryDate = lastDueDate;

   public void Close(int occurrences)
   {
      if (IsOpenEnded) Count = Math.Max(1, occurrences);
   }

   public RecurrencyState Snapshot() => new(PatternID, AccountID, EntryValue, Type, Count, InitialDate);

   public static Recurrency FromState(string resourceId, RecurrencyState state, long patternId)
   {
      var series = new Recurrency { ResourceID = resourceId, EntryDate = state.InitialDate };
      series.RevertTo(state, patternId);
      return series;
   }

   public void RevertTo(RecurrencyState state, long patternId)
   {
      PatternID = patternId;
      AccountID = state.AccountId;
      EntryValue = state.Value;
      Type = state.Type;
      Count = state.Count;
      InitialDate = state.InitialDate;
   }
}

public sealed record RecurrencyState(long PatternId, long AccountId, decimal Value, short Type, int Count, DateTime InitialDate)
{
   /// <summary>Pattern ids are ignored because patterns are recreated.</summary>
   public bool Matches(RecurrencyState other) => this with { PatternId = 0 } == other with { PatternId = 0 };
}

public class Balance : LegacyEntity, ITenantOwned
{
   private Balance() { }

   public string ResourceID { get; private set; } = default!;
   public long AccountID { get; private set; }
   public DateTime Date { get; private set; }

   public decimal TotalValue { get; private set; }

   public decimal PaidValue { get; private set; }

   public static Balance For(string resourceId, long accountId, DateTime month) =>
      new() { ResourceID = resourceId, AccountID = accountId, Date = LedgerRules.MonthOf(month) };

   public void Set(decimal total, decimal paid)
   {
      TotalValue = total;
      PaidValue = paid;
   }
}

/// <summary>Ceiling per pattern of version 6, read as a fallback.</summary>
public class LegacyBudget : LegacyEntity, ITenantOwned
{
   private LegacyBudget() { }

   public long BudgetID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public long PatternID { get; private set; }
   public Pattern? Pattern { get; private set; }
   public decimal Value { get; private set; }
}

/// <summary>Zero means no ceiling, even when version 6 had one.</summary>
public class CategoryBudget : ITenantOwned
{
   private CategoryBudget() { }

   public string ResourceID { get; private set; } = default!;
   public long CategoryID { get; private set; }
   public decimal Value { get; private set; }
   public DateTime UpdatedAt { get; private set; }

   public static CategoryBudget For(string resourceId, long categoryId, decimal value)
   {
      var budget = new CategoryBudget { ResourceID = resourceId, CategoryID = categoryId };
      budget.Change(value);
      return budget;
   }

   public void Change(decimal value)
   {
      Value = value == 0 ? 0 : Require.Amount(value, "value");
      UpdatedAt = DateTime.UtcNow;
   }

   public BudgetState Snapshot() => new(Value);
}

public sealed record BudgetState(decimal Value);
