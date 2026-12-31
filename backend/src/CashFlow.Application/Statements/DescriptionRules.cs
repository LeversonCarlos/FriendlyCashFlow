using CashFlow.Domain.Statements;

namespace CashFlow.Application.Statements;

/// <summary>What a statement description means for some amounts and days. A limit left out is no limit.</summary>
public sealed record DescriptionRule(decimal? MinValue, decimal? MaxValue, WeekDays Days, string Text, long? CategoryId)
{
   public bool Covers(decimal value, DateOnly date) =>
      Days.HasFlag(date.WeekDay()) && value >= (MinValue ?? 0) && value <= (MaxValue ?? decimal.MaxValue);

   /// <summary>Some amount on some day falls under both.</summary>
   public bool Meets(DescriptionRule other) =>
      (Days & other.Days) != WeekDays.None
      && (MinValue ?? 0) <= (other.MaxValue ?? decimal.MaxValue) && (other.MinValue ?? 0) <= (MaxValue ?? decimal.MaxValue);
}

/// <summary>One of the things a statement description turned out to be, with what was seen of it.</summary>
public sealed record KnownAnswer(string Text, long? CategoryId, int Uses, DateTime LastSeen, decimal? Lowest, decimal? Highest, WeekDays Days);

/// <summary>
/// Turns what was seen into rules: which amounts and which days tell the answers of one description apart.
/// Pure: nothing here touches the database.
/// </summary>
public static class DescriptionRules
{
   /// <summary>Amounts this many times apart are two different things whatever the day; closer than that, the day is asked first.</summary>
   private const decimal FarApart = 1.5m;

   public static IReadOnlyList<DescriptionRule> From(IReadOnlyCollection<KnownAnswer> answers)
   {
      // An answer learned before amounts were kept says nothing against the ones that have theirs; it comes back when seen again.
      var measured = answers.Where(x => x.Lowest.HasValue && x.Highest.HasValue).ToList();
      return answers.Count == 0 ? [] : Split(measured.Count > 0 ? measured : [.. answers], null, null, WeekDays.All);
   }

   private static IReadOnlyList<DescriptionRule> Split(List<KnownAnswer> answers, decimal? min, decimal? max, WeekDays days)
   {
      if (answers.Count > 1 && answers[0].Lowest.HasValue)
      {
         var sorted = answers.OrderBy(x => x.Lowest).ToList();
         var gap = Enumerable.Range(1, sorted.Count - 1)
            .Select(at => (At: at, Below: sorted.Take(at).Max(x => x.Highest!.Value), Above: sorted[at].Lowest!.Value))
            .Where(x => x.Above > x.Below)
            .OrderByDescending(x => x.Above / x.Below)
            .FirstOrDefault();
         if (gap.At > 0 && gap.Above >= gap.Below * FarApart) return ByValue();

         var workdays = answers.Where(x => x.Days != WeekDays.None && (x.Days & WeekDays.Weekend) == WeekDays.None).ToList();
         var weekend = answers.Where(x => x.Days != WeekDays.None && (x.Days & WeekDays.Workdays) == WeekDays.None).ToList();
         if (workdays.Count > 0 && weekend.Count > 0 && workdays.Count + weekend.Count == answers.Count)
            return [.. Split(workdays, min, max, WeekDays.Workdays), .. Split(weekend, min, max, WeekDays.Weekend)];

         if (gap.At > 0) return ByValue();

         IReadOnlyList<DescriptionRule> ByValue()
         {
            var limit = Limit(gap.Below, gap.Above);
            return [.. Split(sorted[..gap.At], min, limit, days), .. Split(sorted[gap.At..], limit + 0.01m, max, days)];
         }
      }

      // What was seen once, among others that come back, was an exception: without it they may tell apart.
      var usual = answers.Where(x => x.Uses > 1).ToList();
      if (usual.Count > 0 && usual.Count < answers.Count) return Split(usual, min, max, days);

      // One answer, or several that neither the amount nor the day tells apart: the most frequent one.
      var answer = answers.OrderByDescending(x => x.Uses).ThenByDescending(x => x.LastSeen).First();
      return [new DescriptionRule(min, max, days, answer.Text, answer.CategoryId)];
   }

   /// <summary>Halfway between the two, in whole money when there is room for it.</summary>
   private static decimal Limit(decimal below, decimal above)
   {
      var middle = (below + above) / 2;
      var whole = Math.Floor(middle);
      return whole >= below ? whole : Math.Max(below, Math.Round(middle - 0.005m, 2));
   }
}
