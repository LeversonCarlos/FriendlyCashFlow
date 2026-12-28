using CashFlow.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Common;

/// <summary>
/// Converts between the calendar dates of the API and the <c>datetime2</c> columns of the legacy schema.
/// </summary>
public sealed class DateConvention(IOptions<CompatibilityOptions> options, TimeProvider clock)
{
   private readonly TimeSpan _timeOfDay = options.Value.EntryTimeOfDay;

   public DateTime ToStored(DateOnly date) => date.ToDateTime(TimeOnly.MinValue).Add(_timeOfDay);

   public static DateOnly ToDate(DateTime stored) => DateOnly.FromDateTime(stored);

   public static DateOnly? ToDate(DateTime? stored) => stored.HasValue ? DateOnly.FromDateTime(stored.Value) : null;

   public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

   public DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

   /// <summary>The instant a calendar day starts in the time zone of the server, in UTC. Used to filter timestamps by day.</summary>
   public DateTime UtcStartOf(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), clock.LocalTimeZone);

   /// <summary>Half-open interval <c>[start, end)</c> of a calendar month.</summary>
   public static (DateTime Start, DateTime End) Month(int year, int month)
   {
      if (year is < 1900 or > 2200 || month is < 1 or > 12) throw Errors.Validation("month", "Período inválido.");
      var start = new DateTime(year, month, 1);
      return (start, start.AddMonths(1));
   }

   /// <summary>Half-open interval covering whole months, from the month of <paramref name="from"/> to the month of <paramref name="to"/>.</summary>
   public static (DateTime Start, DateTime End) Months(DateOnly from, DateOnly to)
   {
      if (to < from) (from, to) = (to, from);
      var start = new DateTime(from.Year, from.Month, 1);
      var end = new DateTime(to.Year, to.Month, 1).AddMonths(1);
      if (MonthsBetween(start, end) > 600) throw Errors.Validation("from", "Período máximo de 50 anos.");
      return (start, end);
   }

   public static int MonthsBetween(DateTime start, DateTime end) => (end.Year - start.Year) * 12 + end.Month - start.Month;

   public static IEnumerable<DateTime> EachMonth(DateTime start, DateTime end)
   {
      for (var month = start; month < end; month = month.AddMonths(1)) yield return month;
   }
}

public sealed record Paged<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
