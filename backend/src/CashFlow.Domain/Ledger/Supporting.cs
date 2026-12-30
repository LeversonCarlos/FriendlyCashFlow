using CashFlow.Domain.Common;

namespace CashFlow.Domain.Ledger;

/// <summary>
/// A remembered combination of type + category + description. Powers the suggestions while
/// typing and anchors recurrences. <see cref="Count"/> is the number of entries using it.
/// </summary>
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

/// <summary>A series of entries that repeats: installments of a purchase or a fixed bill.</summary>
public class Recurrency : LegacyEntity, ITenantOwned
{
   public const int MaxOccurrences = 360;

   private Recurrency() { }

   public long RecurrencyID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public long PatternID { get; private set; }
   public long AccountID { get; private set; }
   public decimal EntryValue { get; private set; }

   /// <summary>Due date of the last scheduled entry.</summary>
   public DateTime EntryDate { get; private set; }
   public short Type { get; private set; }

   /// <summary>Number of occurrences; zero means an open-ended series.</summary>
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

   /// <summary>What the occurrences still to come are worth.</summary>
   public void Reprice(decimal value) => EntryValue = Require.Amount(value, "value");

   /// <summary>Changes how many occurrences the series has; zero makes it open-ended.</summary>
   public void Resize(int count) => Count = Occurrences(count, "count");

   private static int Occurrences(int count, string field) => count is < 0 or 1 or > MaxOccurrences
      ? throw new DomainException("A quantidade de repetições deve ser 0 (sem fim) ou entre 2 e {0}.", MaxOccurrences) { Field = field }
      : count;

   /// <summary>Follows a change applied to the remaining occurrences of the series.</summary>
   public void Retarget(long? patternId, long accountId, decimal value)
   {
      if (patternId.HasValue) PatternID = patternId.Value;
      AccountID = accountId;
      EntryValue = value;
   }

   public void ScheduledUntil(DateTime lastDueDate) => EntryDate = lastDueDate;

   /// <summary>Turns an open-ended series into a finished one with the occurrences that already happened.</summary>
   public void Close(int occurrences)
   {
      if (IsOpenEnded) Count = Math.Max(1, occurrences);
   }

   public RecurrencyState Snapshot() => new(PatternID, AccountID, EntryValue, Type, Count, InitialDate);

   /// <summary>Brings back a series that was removed. The date of its last entry is recalculated by the ledger.</summary>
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

/// <summary>Memento of a <see cref="Recurrency"/>, without the date of its last entry, which is derived.</summary>
public sealed record RecurrencyState(long PatternId, long AccountId, decimal Value, short Type, int Count, DateTime InitialDate)
{
   /// <summary>Pattern ids are ignored: a pattern is forgotten and remembered again as entries come and go.</summary>
   public bool Matches(RecurrencyState other) => this with { PatternId = 0 } == other with { PatternId = 0 };
}

/// <summary>Monthly aggregate of an account. <see cref="Date"/> holds the first day of the month.</summary>
public class Balance : LegacyEntity, ITenantOwned
{
   private Balance() { }

   public string ResourceID { get; private set; } = default!;
   public long AccountID { get; private set; }
   public DateTime Date { get; private set; }

   /// <summary>Sum of every entry of the month, paid or not.</summary>
   public decimal TotalValue { get; private set; }

   /// <summary>Sum of the paid entries of the month.</summary>
   public decimal PaidValue { get; private set; }

   public static Balance For(string resourceId, long accountId, DateTime month) =>
      new() { ResourceID = resourceId, AccountID = accountId, Date = LedgerRules.MonthOf(month) };

   public void Set(decimal total, decimal paid)
   {
      TotalValue = total;
      PaidValue = paid;
   }
}

/// <summary>Budget of the previous versions, defined per pattern. The application budgets by category and reads this as a fallback.</summary>
public class LegacyBudget : LegacyEntity, ITenantOwned
{
   private LegacyBudget() { }

   public long BudgetID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public long PatternID { get; private set; }
   public Pattern? Pattern { get; private set; }
   public decimal Value { get; private set; }
}

/// <summary>
/// Monthly spending ceiling (or income target) of a category. Lives in a table of its own.
/// A value of zero says the category has no ceiling, against one inherited from the previous version.
/// </summary>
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

/// <summary>Memento of a <see cref="CategoryBudget"/>.</summary>
public sealed record BudgetState(decimal Value);
