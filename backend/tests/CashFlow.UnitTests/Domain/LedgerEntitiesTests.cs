using CashFlow.Domain;
using CashFlow.Domain.Common;
using CashFlow.Domain.Ledger;

namespace CashFlow.UnitTests.Domain;

public class EntryTests
{
   private const string Workspace = "ws";
   private static readonly DateTime Due = new(2026, 3, 10, 15, 0, 0);

   private static Entry Expense(decimal value = 50m) => Entry.Create(Workspace, EntryType.Expense, "  Mercado  ", value, Due, accountId: 1);

   [Fact]
   public void A_new_entry_is_pending_and_dated_by_its_due_date()
   {
      var entry = Expense();
      Assert.False(entry.Paid);
      Assert.Null(entry.PayDate);
      Assert.Equal(Due, entry.SearchDate);
      Assert.Equal("Mercado", entry.Text);
   }

   [Fact]
   public void The_value_is_stored_positive_and_signed_by_the_type()
   {
      var expense = Expense(-50.005m);
      Assert.Equal(50.00m, expense.EntryValue);
      Assert.Equal(-50.00m, expense.SignedValue);
      Assert.Equal(80m, Entry.Create(Workspace, EntryType.Income, "Salário", 80m, Due, 1).SignedValue);
   }

   [Theory]
   [InlineData(0)]
   [InlineData(0.004)]
   public void A_zero_value_is_rejected(double value) =>
      Assert.Equal("value", Assert.Throws<DomainException>(() => Expense((decimal)value)).Field);

   [Fact]
   public void An_entry_without_type_is_rejected() =>
      Assert.Equal("type", Assert.Throws<DomainException>(() => Entry.Create(Workspace, EntryType.None, "x", 1m, Due, 1)).Field);

   [Fact]
   public void Paying_moves_the_entry_to_the_pay_date_and_unpaying_brings_it_back()
   {
      var entry = Expense();
      var paidOn = Due.AddDays(5);

      entry.Pay(paidOn);
      Assert.True(entry.Paid);
      Assert.Equal(paidOn, entry.SearchDate);

      entry.Unpay();
      Assert.False(entry.Paid);
      Assert.Null(entry.PayDate);
      Assert.Equal(Due, entry.SearchDate);
   }

   [Fact]
   public void A_transfer_leg_is_born_paid_and_cannot_be_unpaid_or_described()
   {
      var leg = Entry.TransferLeg(Workspace, EntryType.Expense, "abc", "Transferência para Poupança", 100m, Due, 1);
      Assert.True(leg.IsTransfer);
      Assert.True(leg.Paid);
      Assert.Equal(Due, leg.PayDate);
      Assert.Throws<DomainException>(leg.Unpay);
      Assert.Throws<DomainException>(() => leg.Describe("Outro texto", null, null));
   }

   [Fact]
   public void Rescheduling_a_transfer_leg_keeps_it_settled_on_the_new_date()
   {
      var leg = Entry.TransferLeg(Workspace, EntryType.Income, "abc", "Transferência de Carteira", 100m, Due, 2);
      leg.Reschedule(Due.AddDays(3));
      Assert.Equal(Due.AddDays(3), leg.SearchDate);
   }

   [Fact]
   public void A_category_of_the_other_type_is_rejected()
   {
      var income = Category.Create(Workspace, EntryType.Income, "Salário", null);
      Assert.Equal("categoryId", Assert.Throws<DomainException>(() => Expense().Describe("Mercado", income, 1)).Field);
   }

   [Fact]
   public void Without_category_there_is_no_pattern()
   {
      var entry = Expense();
      entry.Describe("Mercado", null, patternId: 9);
      Assert.Null(entry.PatternID);
   }
}

public class CategoryTests
{
   private static Category Root(string name, EntryType type = EntryType.Expense) => Category.Create("ws", type, name, null);

   [Fact]
   public void The_path_is_built_from_the_parent()
   {
      var child = Category.Create("ws", EntryType.Expense, "Energia", Root("Moradia"));
      Assert.Equal("Moradia / Energia", child.HierarchyText);
      Assert.Equal(1, child.Level);
   }

   [Fact]
   public void A_plain_slash_is_fine_but_the_level_separator_is_not()
   {
      Assert.Equal("Água/Esgoto", Root("Água/Esgoto").Text);
      Assert.Equal("text", Assert.Throws<DomainException>(() => Root("Água / Esgoto")).Field);
   }

   [Fact]
   public void A_parent_of_another_type_is_rejected() =>
      Assert.Equal("parentId", Assert.Throws<DomainException>(() => Category.Create("ws", EntryType.Expense, "x", Root("Salário", EntryType.Income))).Field);

   [Fact]
   public void Descendants_follow_a_renamed_ancestor()
   {
      var parent = Root("Casa");
      var child = Category.Create("ws", EntryType.Expense, "Energia", parent);
      parent.Place("Moradia", null);
      child.FollowParent(parent);
      Assert.Equal("Moradia / Energia", child.HierarchyText);
   }
}

public class AccountTests
{
   [Fact]
   public void A_credit_card_needs_the_due_day_of_its_invoice() =>
      Assert.Equal("dueDay", Assert.Throws<DomainException>(() => Account.Open("ws", "Cartão", AccountType.CreditCard)).Field);

   [Fact]
   public void Only_credit_cards_keep_an_invoice_cycle()
   {
      var account = Account.Open("ws", "Cartão", AccountType.CreditCard, closingDay: 3, dueDay: 10);
      Assert.Equal((short)10, account.DueDay);

      account.Change("Conta", AccountType.Bank, active: true, closingDay: 3, dueDay: 10);
      Assert.Null(account.DueDay);
      Assert.Null(account.ClosingDay);
   }

   [Theory]
   [InlineData(0)]
   [InlineData(32)]
   public void The_due_day_must_exist_in_a_month(short day) =>
      Assert.Throws<DomainException>(() => Account.Open("ws", "Cartão", AccountType.CreditCard, dueDay: day));
}

public class RecurrencyTests
{
   [Theory]
   [InlineData(1)]
   [InlineData(-1)]
   [InlineData(361)]
   public void The_number_of_occurrences_is_zero_or_from_two_up(int count) =>
      Assert.Equal("recurrence.count", Assert.Throws<DomainException>(() => Start(count)).Field);

   [Fact]
   public void Closing_an_open_series_fixes_its_size()
   {
      var series = Start(0);
      Assert.True(series.IsOpenEnded);
      series.Close(7);
      Assert.Equal(7, series.Count);
      Assert.False(series.IsOpenEnded);
   }

   [Fact]
   public void Closing_a_finite_series_changes_nothing()
   {
      var series = Start(12);
      series.Close(3);
      Assert.Equal(12, series.Count);
   }

   private static Recurrency Start(int count) =>
      Recurrency.Start("ws", 1, 1, 100m, RecurrenceType.Monthly, count, new DateTime(2026, 1, 1), new DateTime(2026, 12, 1));
}
