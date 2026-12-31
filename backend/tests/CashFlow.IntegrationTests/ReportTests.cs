using CashFlow.Api.Endpoints;
using System.Net;
using CashFlow.Application.Accounts;
using CashFlow.Application.Categories;
using CashFlow.Application.Insights;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;

namespace CashFlow.IntegrationTests;

/// <summary>
/// Reports over a period: what it is compared with, what its averages count, and what the investments paid.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReportTests(ApiFactory api)
{
   private sealed record Household(ApiSession Session, AccountDto Bank, CategoryDto Housing, CategoryDto Condo, CategoryDto Leisure);

   /// <summary>Two years of a made-up household: income doubles, housing follows it, leisure shrinks.</summary>
   private async Task<Household> TwoYearsAsync()
   {
      var ana = await api.RegisterAsync();
      var bank = await ana.Account("Banco");
      var housing = await ana.Category("Casa própria");
      var condo = await ana.Category("Condomínio do prédio", parentId: housing.Id);
      var leisure = await ana.Category("Lazer da família");

      await ana.Income(bank.Id, 10_000m, new DateOnly(2024, 12, 5), paid: true);
      await ana.Expense(bank.Id, 2_000m, new DateOnly(2024, 12, 10), "Condomínio", condo.Id, paid: true);
      await ana.Expense(bank.Id, 500m, new DateOnly(2024, 12, 20), "Cinema e pizza", leisure.Id, paid: true);

      await ana.Expense(bank.Id, 300m, new DateOnly(2025, 11, 20), "Cinema e pizza", leisure.Id, paid: true);
      await ana.Income(bank.Id, 20_000m, new DateOnly(2025, 12, 5), paid: true);
      await ana.Expense(bank.Id, 3_000m, new DateOnly(2025, 12, 10), "Condomínio", condo.Id, paid: true);
      await ana.Expense(bank.Id, 1_000m, new DateOnly(2025, 12, 12), "Reforma", housing.Id, paid: true);
      return new Household(ana, bank, housing, condo, leisure);
   }

   [Fact]
   public async Task Each_category_is_set_against_the_period_right_before()
   {
      var home = await TwoYearsAsync();

      var report = await home.Session.Get<CategoryReportDto>("reports/categories?from=2025-01-01&to=2025-12-31");

      Assert.Equal((new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31)), (report.PreviousFrom, report.PreviousTo));
      Assert.Equal((4_300m, 2_500m), (report.Total, report.PreviousTotal));
      Assert.Equal([("Casa própria", 4_000m, 2_000m), ("Lazer da família", 300m, 500m)], report.Items.Select(x => (x.Text, x.Total, x.Previous)));

      // What was spent before and not anymore is a change too: it stays on the list, with nothing now.
      var spring = await home.Session.Get<CategoryReportDto>("reports/categories?from=2025-12-01&to=2025-12-31");
      Assert.Equal([("Casa própria", 4_000m, 0m), ("Lazer da família", 0m, 300m)], spring.Items.Select(x => (x.Text, x.Total, x.Previous)));
   }

   [Fact]
   public async Task The_same_period_can_be_read_by_description_inside_a_category_or_across_all_of_them()
   {
      var home = await TwoYearsAsync();
      // Written in another case it is still the same thing, and the latest way of writing it is the one shown.
      await home.Session.Expense(home.Bank.Id, 50m, new DateOnly(2025, 12, 28), "CINEMA E PIZZA", home.Leisure.Id, paid: true);

      var all = await home.Session.Get<CategoryReportDto>("reports/categories?from=2025-01-01&to=2025-12-31&by=description");
      Assert.Equal(
         [("Condomínio", "Casa própria / Condomínio do prédio", 3_000m, 2_000m), ("Reforma", "Casa própria", 1_000m, 0m), ("CINEMA E PIZZA", "Lazer da família", 350m, 500m)],
         all.Items.Select(x => (x.Text, x.CategoryText!, x.Total, x.Previous)));
      Assert.Equal((300m, 50m), (all.Items[2].Monthly[10], all.Items[2].Monthly[11]));
      Assert.Equal(0, all.Folded);

      var housing = await home.Session.Get<CategoryReportDto>($"reports/categories?from=2025-01-01&to=2025-12-31&by=description&parentId={home.Housing.Id}");
      Assert.Equal(["Condomínio", "Reforma"], housing.Items.Select(x => x.Text));

      await home.Session.Fail(HttpStatusCode.NotFound, HttpMethod.Get, "reports/categories?from=2025-01-01&to=2025-12-31&parentId=999999");
      await home.Session.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, "reports/categories?from=2025-01-01&to=2025-12-31&by=outro");
   }

   [Fact]
   public async Task Past_the_fifty_largest_descriptions_the_rest_is_added_up_in_the_last_line()
   {
      var ana = await api.RegisterAsync();
      var bank = await ana.Account("Banco");
      for (var i = 1; i <= 53; i++) await ana.Expense(bank.Id, i, new DateOnly(2025, 12, 10), $"Compra {(char)('A' + i / 26)}{(char)('A' + i % 26)}", paid: true);

      var report = await ana.Get<CategoryReportDto>("reports/categories?from=2025-12-01&to=2025-12-31&by=description");

      Assert.Equal((51, 3, "Outras 3 descrições", 1m + 2m + 3m), (report.Items.Count, report.Folded, report.Items[^1].Text, report.Items[^1].Total));
      Assert.Equal(53 * 54 / 2, report.Total);
   }

   [Fact]
   public async Task An_average_counts_from_the_first_month_recorded_to_the_current_one()
   {
      var home = await TwoYearsAsync();

      // Ten years asked for, thirteen months recorded: from December 2024 to December 2025.
      var cashflow = await home.Session.Get<CashflowReportDto>("reports/cashflow?from=2016-01-01&to=2025-12-31");
      Assert.Equal((new DateOnly(2024, 12, 1), new DateOnly(2025, 12, 1)), (cashflow.AverageFrom, cashflow.AverageTo));
      Assert.Equal(Math.Round(30_000m / 13, 2), cashflow.AverageIncome);
      var categories = await home.Session.Get<CategoryReportDto>("reports/categories?from=2016-01-01&to=2025-12-31");
      Assert.Equal((cashflow.AverageFrom, cashflow.AverageTo), (categories.AverageFrom, categories.AverageTo));
      Assert.Equal(Math.Round(6_000m / 13, 2), categories.Items[0].MonthlyAverage);

      // What is scheduled for the months ahead is in the totals and out of the average.
      var today = DateOnly.FromDateTime(DateTime.Today);
      var month = new DateOnly(today.Year, today.Month, 1);
      await home.Session.Income(home.Bank.Id, 600m, month, paid: true);
      await home.Session.Income(home.Bank.Id, 900m, month.AddMonths(1));
      var ahead = await home.Session.Get<CashflowReportDto>($"reports/cashflow?from={month:yyyy-MM-dd}&to={month.AddMonths(3).AddDays(-1):yyyy-MM-dd}");
      Assert.Equal((1_500m, 600m, month), (ahead.Income, ahead.AverageIncome, ahead.AverageTo));
   }

   [Fact]
   public async Task The_yield_of_the_investments_is_what_they_paid_over_the_balance_they_held()
   {
      var ana = await api.RegisterAsync();
      var bank = await ana.Account("Banco");
      var bonds = await ana.Account("Tesouro", AccountType.Investment);
      await ana.Post<TransferDto>("transfers", new TransferInput(bank.Id, bonds.Id, 10_000m, new DateOnly(2024, 12, 1)));
      await ana.Income(bonds.Id, 50m, new DateOnly(2025, 1, 31), "Rendimento", paid: true);
      await ana.Income(bonds.Id, 50m, new DateOnly(2025, 2, 28), "Rendimento", paid: true);
      await ana.Income(bonds.Id, 50m, new DateOnly(2025, 3, 31), "Rendimento", paid: true);
      await ana.Expense(bonds.Id, 10m, new DateOnly(2025, 3, 31), "Imposto", paid: true);
      // Income elsewhere is not yield.
      await ana.Income(bank.Id, 9_999m, new DateOnly(2025, 2, 5), paid: true);

      var report = await ana.Get<YieldReportDto>("reports/yield?from=2024-12-01&to=2025-03-31");

      Assert.Equal([new AccountReferenceDto(bonds.Id, "Tesouro")], report.Accounts);
      Assert.Equal(
      [
         // The money arrived by transfer: a balance, no yield.
         new YieldYearDto(2024, 1, 0m, 10_000m, 0m),
         // 140 over an average of 10,096.67 held at the end of each month.
         new YieldYearDto(2025, 3, 140m, 10_096.67m, 0.0139m)
      ], report.Years);

      // Before there was any money, there is no rate to speak of.
      var before = await ana.Get<YieldReportDto>("reports/yield?from=2024-01-01&to=2024-06-30");
      Assert.Equal((0m, 0m, (decimal?)null), (before.Years[0].Yield, before.Years[0].AverageBalance, before.Years[0].Rate));
   }

   [Fact]
   public async Task The_cash_flow_report_has_one_row_per_month_of_the_range_asked_for()
   {
      var home = await TwoYearsAsync();

      foreach (var (from, months) in new[] { ("2025-07-01", 6), ("2025-01-01", 12), ("2024-01-01", 24) })
      {
         var report = await home.Session.Get<CashflowReportDto>($"reports/cashflow?from={from}&to=2025-12-31");
         Assert.Equal(months, report.Months.Count);
         Assert.Equal((2025, 12, 20_000m), (report.Months[^1].Year, report.Months[^1].Month, report.Months[^1].Income));
      }
      Assert.Equal(30_000m, (await home.Session.Get<CashflowReportDto>("reports/cashflow?from=2024-01-01&to=2025-12-31")).Income);
   }
}
