namespace CashFlow.Domain.Ledger;

/// <summary>Shared with version 6: changing any of these breaks a rollback.</summary>
public static class LedgerRules
{
   private static readonly DateTime SortingEpoch = new(1901, 1, 1);

   /// <summary>Days since 1901-01-01, rounded like the Convert.ToInt64 of version 6, with the id as the fraction.</summary>
   public static decimal Sorting(DateTime searchDate, long entryId)
   {
      decimal sorting = Convert.ToInt64(searchDate.Subtract(SortingEpoch).TotalDays);
      sorting += entryId / (decimal)Math.Pow(10, entryId.ToString().Length);
      return sorting;
   }

   public static DateTime SearchDate(DateTime dueDate, bool paid, DateTime? payDate) =>
      paid && payDate.HasValue ? payDate.Value : dueDate;

   public static DateTime MonthOf(DateTime date) => new(date.Year, date.Month, 1);

   /// <summary>Counted from the first occurrence, so month ends do not drift.</summary>
   public static DateTime Occurrence(DateTime first, RecurrenceType frequency, int index) => frequency switch
   {
      RecurrenceType.Weekly => first.AddDays(7 * index),
      RecurrenceType.Bimonthly => first.AddMonths(2 * index),
      RecurrenceType.Quarterly => first.AddMonths(3 * index),
      RecurrenceType.SemiYearly => first.AddMonths(6 * index),
      RecurrenceType.Yearly => first.AddYears(index),
      _ => first.AddMonths(index)
   };

   public static void Redate(IReadOnlyList<Entry> schedule, Entry from, RecurrenceType frequency)
   {
      var start = schedule.ToList().IndexOf(from);
      for (var index = start + 1; index < schedule.Count; index++)
         if (!schedule[index].Paid) schedule[index].Reschedule(Occurrence(from.DueDate, frequency, index - start));
   }

   public static decimal[] SplitInstallments(decimal total, int parts)
   {
      ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parts);
      var each = Math.Round(total / parts, 2, MidpointRounding.ToZero);
      var result = Enumerable.Repeat(each, parts).ToArray();
      result[0] += total - each * parts;
      return result;
   }

   public static RecurrenceType InferFrequency(double medianGapInDays) => medianGapInDays switch
   {
      <= 10 => RecurrenceType.Weekly,
      <= 45 => RecurrenceType.Monthly,
      <= 75 => RecurrenceType.Bimonthly,
      <= 135 => RecurrenceType.Quarterly,
      <= 270 => RecurrenceType.SemiYearly,
      _ => RecurrenceType.Yearly
   };

   public static decimal MonthlyEquivalent(decimal value, RecurrenceType frequency) => frequency switch
   {
      RecurrenceType.Weekly => Math.Round(value * 52m / 12m, 2),
      RecurrenceType.Bimonthly => Math.Round(value / 2m, 2),
      RecurrenceType.Quarterly => Math.Round(value / 3m, 2),
      RecurrenceType.SemiYearly => Math.Round(value / 6m, 2),
      RecurrenceType.Yearly => Math.Round(value / 12m, 2),
      _ => value
   };
}
