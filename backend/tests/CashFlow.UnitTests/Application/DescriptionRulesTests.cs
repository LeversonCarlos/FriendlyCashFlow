using CashFlow.Application.Statements;
using CashFlow.Domain.Statements;

namespace CashFlow.UnitTests.Application;

/// <summary>What was seen of a statement description becomes the rules that tell its uses apart.</summary>
public class DescriptionRulesTests
{
   private static readonly DateOnly Wednesday = new(2026, 2, 4);
   private static readonly DateOnly Saturday = new(2026, 2, 7);

   private static KnownAnswer Seen(string text, int uses, decimal lowest, decimal highest, WeekDays days = WeekDays.All, long? category = null) =>
      new(text, category, uses, DateTime.UnixEpoch, lowest, highest, days);

   private static string? Answer(IReadOnlyList<DescriptionRule> rules, decimal value, DateOnly date) => rules.FirstOrDefault(x => x.Covers(value, date))?.Text;

   [Fact]
   public void One_answer_is_for_any_amount_and_day()
   {
      var rule = Assert.Single(DescriptionRules.From([Seen("Padaria", 3, 10m, 40m, WeekDays.Monday, category: 7)]));

      Assert.Equal(new DescriptionRule(null, null, WeekDays.All, "Padaria", 7), rule);
      Assert.Empty(DescriptionRules.From([]));
   }

   [Fact]
   public void Amounts_far_apart_are_told_apart_by_a_limit_between_them()
   {
      var rules = DescriptionRules.From([Seen("Compra do mês", 2, 85.17m, 310m), Seen("Pãezinhos", 9, 8.20m, 40.86m)]);

      Assert.Equal([(null, 63m, "Pãezinhos"), (63.01m, null, "Compra do mês")], rules.Select(x => (x.MinValue, x.MaxValue, x.Text)));
      Assert.Equal(("Pãezinhos", "Compra do mês"), (Answer(rules, 63m, Saturday), Answer(rules, 63.01m, Saturday)));
   }

   [Fact]
   public void Close_amounts_are_told_apart_by_the_days_when_one_is_of_the_week_and_the_other_of_the_weekend()
   {
      var rules = DescriptionRules.From([Seen("Almoço", 6, 28m, 60m, WeekDays.Tuesday | WeekDays.Wednesday), Seen("Jantar", 3, 45m, 90m, WeekDays.Saturday)]);

      Assert.Equal([(WeekDays.Workdays, "Almoço"), (WeekDays.Weekend, "Jantar")], rules.Select(x => (x.Days, x.Text)));
      Assert.Equal(("Almoço", "Jantar"), (Answer(rules, 50m, Wednesday), Answer(rules, 50m, Saturday)));
   }

   [Fact]
   public void Three_answers_may_need_the_amount_and_the_day()
   {
      var rules = DescriptionRules.From(
         [Seen("Festa", 2, 400m, 700m), Seen("Almoço", 6, 28m, 60m, WeekDays.Workdays), Seen("Jantar", 3, 45m, 90m, WeekDays.Weekend)]);

      Assert.Equal(("Almoço", "Jantar", "Festa"), (Answer(rules, 50m, Wednesday), Answer(rules, 50m, Saturday), Answer(rules, 500m, Wednesday)));
   }

   [Fact]
   public void When_nothing_tells_them_apart_the_most_frequent_answers()
   {
      var rules = DescriptionRules.From([Seen("Remédios", 5, 10m, 200m), Seen("Presente", 2, 30m, 150m)]);

      Assert.Equal("Remédios", Assert.Single(rules).Text);
   }

   [Fact]
   public void Something_seen_once_is_set_aside_only_when_it_is_in_the_way()
   {
      // Overlapping both of the others, the exception would hide the limit that is there.
      var hidden = DescriptionRules.From([Seen("Pãezinhos", 9, 8m, 40m), Seen("Compra do mês", 3, 90m, 310m), Seen("Bolo", 1, 30m, 100m)]);
      Assert.Equal(["Pãezinhos", "Compra do mês"], hidden.Select(x => x.Text));

      // Far from everything else, it is a rule from the first time.
      var far = DescriptionRules.From([Seen("Pãezinhos", 9, 8m, 40m), Seen("Compra do mês", 1, 210m, 210m)]);
      Assert.Equal("Compra do mês", Answer(far, 250m, Wednesday));
   }

   [Fact]
   public void An_answer_learned_before_amounts_were_kept_waits_for_one()
   {
      var old = new KnownAnswer("Jantar", null, 12, DateTime.UnixEpoch, null, null, WeekDays.None);

      Assert.Equal("Jantar", Assert.Single(DescriptionRules.From([old])).Text);
      Assert.Equal("Pãezinhos", Assert.Single(DescriptionRules.From([old, Seen("Pãezinhos", 1, 14m, 14m)])).Text);
   }

   [Fact]
   public void Two_rules_meet_when_some_amount_of_some_day_is_of_both()
   {
      var small = new DescriptionRule(null, 55m, WeekDays.All, "Pãezinhos", null);

      Assert.True(small.Meets(new DescriptionRule(55m, null, WeekDays.All, "Compra do mês", null)));
      Assert.False(small.Meets(new DescriptionRule(55.01m, null, WeekDays.All, "Compra do mês", null)));
      Assert.False((small with { Days = WeekDays.Workdays }).Meets(small with { Days = WeekDays.Weekend }));
   }
}
