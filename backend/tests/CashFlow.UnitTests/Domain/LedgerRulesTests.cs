using CashFlow.Domain;
using CashFlow.Domain.Ledger;

namespace CashFlow.UnitTests.Domain;

public class LedgerRulesTests
{
   [Theory]
   // 15:00 is .625 of a day: the legacy Convert.ToInt64 rounds it up to the next whole day.
   [InlineData("2026-10-19T15:00:00", 31730, "45948.31730")]
   // Midnight is a whole number of days and stays as is.
   [InlineData("2026-10-19T00:00:00", 7, "45947.7")]
   // Exactly noon is a midpoint: banker's rounding goes to the even day, as the legacy code does.
   [InlineData("2026-10-19T12:00:00", 12, "45948.12")]
   [InlineData("2026-10-20T12:00:00", 12, "45948.12")]
   public void Sorting_reproduces_the_legacy_key(string searchDate, long entryId, string expected) =>
      Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), LedgerRules.Sorting(DateTime.Parse(searchDate), entryId));

   [Fact]
   public void Sorting_keeps_insertion_order_within_a_day()
   {
      var day = new DateTime(2026, 5, 10, 15, 0, 0);
      Assert.True(LedgerRules.Sorting(day, 998) < LedgerRules.Sorting(day, 999));
      Assert.True(LedgerRules.Sorting(day, 999) < LedgerRules.Sorting(day.AddDays(1), 1));
   }

   [Fact]
   public void Search_date_is_the_pay_date_only_when_paid()
   {
      var due = new DateTime(2026, 3, 10);
      var paidOn = new DateTime(2026, 3, 12);
      Assert.Equal(paidOn, LedgerRules.SearchDate(due, paid: true, paidOn));
      Assert.Equal(due, LedgerRules.SearchDate(due, paid: false, paidOn));
      Assert.Equal(due, LedgerRules.SearchDate(due, paid: true, null));
   }

   [Fact]
   public void Monthly_occurrences_are_anchored_on_the_first_date()
   {
      var first = new DateTime(2026, 1, 31);
      Assert.Equal(new DateTime(2026, 2, 28), LedgerRules.Occurrence(first, RecurrenceType.Monthly, 1));
      // Anchoring avoids the drift of adding one month at a time (31 → 28 → 28).
      Assert.Equal(new DateTime(2026, 3, 31), LedgerRules.Occurrence(first, RecurrenceType.Monthly, 2));
   }

   [Theory]
   [InlineData(RecurrenceType.Weekly, "2026-01-22")]
   [InlineData(RecurrenceType.Bimonthly, "2026-07-01")]
   [InlineData(RecurrenceType.Quarterly, "2026-10-01")]
   [InlineData(RecurrenceType.SemiYearly, "2027-07-01")]
   [InlineData(RecurrenceType.Yearly, "2029-01-01")]
   public void Occurrence_follows_the_frequency(RecurrenceType frequency, string expected) =>
      Assert.Equal(DateTime.Parse(expected), LedgerRules.Occurrence(new DateTime(2026, 1, 1), frequency, 3));

   [Theory]
   [InlineData(100, 3)]
   [InlineData(1000, 7)]
   [InlineData(0.05, 3)]
   [InlineData(1234.56, 12)]
   public void Installments_always_add_up_to_the_total(double total, int parts)
   {
      var installments = LedgerRules.SplitInstallments((decimal)total, parts);
      Assert.Equal(parts, installments.Length);
      Assert.Equal((decimal)total, installments.Sum());
      Assert.All(installments.Skip(1), x => Assert.Equal(installments[^1], x));
   }

   [Fact]
   public void The_first_installment_absorbs_the_rounding() =>
      Assert.Equal([33.34m, 33.33m, 33.33m], LedgerRules.SplitInstallments(100m, 3));

   [Theory]
   [InlineData(7, RecurrenceType.Weekly)]
   [InlineData(30, RecurrenceType.Monthly)]
   [InlineData(61, RecurrenceType.Bimonthly)]
   [InlineData(91, RecurrenceType.Quarterly)]
   [InlineData(182, RecurrenceType.SemiYearly)]
   [InlineData(365, RecurrenceType.Yearly)]
   public void Frequency_is_inferred_from_the_gap_between_occurrences(double days, RecurrenceType expected) =>
      Assert.Equal(expected, LedgerRules.InferFrequency(days));

   [Fact]
   public void Monthly_equivalent_spreads_a_yearly_bill() =>
      Assert.Equal(100m, LedgerRules.MonthlyEquivalent(1200m, RecurrenceType.Yearly));
}
