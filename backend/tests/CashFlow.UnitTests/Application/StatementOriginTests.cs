using CashFlow.Application.Statements;

namespace CashFlow.UnitTests.Application;

public class StatementOriginTests
{
   private static StatementLine On(string date, string kind = StatementLine.Purchase, StatementInstallment? installment = null) =>
      new(DateOnly.Parse(date), "LOJA MODELO", 10m, kind, installment);

   private static (int, int)? MonthOf(DateOnly? printed, int year, int month, params string[] days) =>
      StatementOrigin.OtherMonth([.. days.Select(x => On(x))], printed, year, month, dueDay: 21, closingDay: null);

   [Fact]
   public void The_month_is_the_one_whose_cycle_has_most_of_the_purchases()
   {
      // Due on the 21st and closing around the 11th: from 12 October to 11 November is the invoice of November.
      string[] november = ["2026-10-13", "2026-10-20", "2026-10-31", "2026-11-05", "2026-11-10"];
      Assert.Null(MonthOf(null, 2026, 11, november));
      Assert.Equal((2026, 11), MonthOf(null, 2026, 10, november));
      Assert.Equal((2026, 11), MonthOf(null, 2026, 12, november));
      Assert.Equal((2026, 11), MonthOf(null, 2025, 11, november));
      Assert.Equal((2027, 1), MonthOf(null, 2026, 12, "2026-12-20", "2026-12-28", "2027-01-05"));
   }

   [Fact]
   public void Purchases_around_the_closing_day_do_not_make_it_another_month()
   {
      Assert.Null(MonthOf(null, 2026, 11, "2026-10-08", "2026-10-09", "2026-10-10"));
      Assert.Null(MonthOf(null, 2026, 11, "2026-11-13", "2026-11-14", "2026-10-20"));
   }

   [Fact]
   public void Installments_and_payments_say_nothing_about_the_month()
   {
      StatementLine[] lines = [On("2026-03-02", installment: new(8, 10)), On("2026-04-02", installment: new(7, 10)), On("2026-08-21", StatementLine.Payment), On("2026-10-20")];
      Assert.Null(StatementOrigin.OtherMonth(lines, null, 2026, 11, 21, null));
      Assert.Null(StatementOrigin.OtherMonth(lines[..3], null, 2026, 11, 21, null));
   }

   [Fact]
   public void The_printed_due_date_is_enough_even_when_the_bank_moves_it_a_few_days()
   {
      Assert.Null(MonthOf(new DateOnly(2026, 11, 20), 2026, 11, "2026-03-02"));
      Assert.Equal((2026, 12), MonthOf(new DateOnly(2026, 12, 21), 2026, 11, "2026-10-20"));
      // Due on the last day of the month, which was a holiday: paid on the first of the next.
      Assert.Null(StatementOrigin.OtherMonth([On("2026-10-20")], new DateOnly(2026, 12, 1), 2026, 11, 30, null));
   }

   [Theory]
   [InlineData(0, 0, false)]
   [InlineData(2, 0, false)]
   [InlineData(3, 1, true)]
   [InlineData(4, 2, false)]
   [InlineData(40, 5, true)]
   public void A_statement_that_leaves_most_of_the_invoice_out_is_suspicious(int recorded, int found, bool expected) =>
      Assert.Equal(expected, StatementOrigin.LeavesMostOut(recorded, found));

   [Theory]
   [InlineData("Vencimento: 20/11/2026", "2026-11-20")]
   [InlineData("Data de vencimento:\n21 DEZ 2026", "2026-12-21")]
   [InlineData("sua fatura vence em breve", null)]
   [InlineData("VENCTO 05/01/2027 - próximo vencimento 05/02/2027", "2027-01-05")]
   [InlineData("Vencimento 20 de novembro de 2026\nVencimento 20/11/2026\nvencimento 01/01/2030", "2026-11-20")]
   public void The_due_date_is_read_from_the_invoice(string text, string? expected) =>
      Assert.Equal(expected is null ? null : DateOnly.Parse(expected), StatementParser.PrintedDueDate(text));

   [Fact]
   public void A_date_without_year_is_of_the_invoice_that_was_sent_not_of_the_one_it_was_sent_for()
   {
      var parsed = StatementParser.Parse("Vencimento 10/01/2027\n28/12 PADARIA MODELO 23,90\n", new DateOnly(2026, 6, 30));
      Assert.Equal((new DateOnly(2027, 1, 10), new DateOnly(2026, 12, 28)), (parsed.DueDate, parsed.Lines.Single().Date));
   }
}
