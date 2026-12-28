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
/// Reports that put years and periods side by side. The index rates come from <see cref="FakeIndexSource"/>:
/// 1% of inflation and 0.5% of interbank rate in every month of 2020 to 2025, so December 2025 is the reference.
/// </summary>
[Collection(ApiCollection.Name)]
public class ComparativeReportTests(ApiFactory api)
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
   public async Task Years_are_put_side_by_side_in_the_money_of_the_time_and_in_the_money_of_today()
   {
      var home = await TwoYearsAsync();

      var report = await home.Session.Get<YearsReportDto>("reports/years?from=2024-01-01&to=2025-12-31");

      Assert.True(report.IndexAvailable);
      Assert.Equal(new IndexReferenceDto("IPCA", 2025, 12), report.Reference);
      // 1% a month for twelve months is 12.68%; what happened in December 2024 is corrected by all of 2025.
      Assert.Equal(
      [
         new YearTotalsDto(2024, 12, 10_000m, 2_500m, 7_500m, 0.75m, 0.1268m, new RealAmountsDto(11_268.25m, 2_817.06m, 8_451.19m)),
         // November is one month away from the reference; December is the reference itself.
         new YearTotalsDto(2025, 12, 20_000m, 4_300m, 15_700m, 0.785m, 0.1268m, new RealAmountsDto(20_000m, 4_303m, 15_697m))
      ], report.Years);

      // Whole months of whatever dates are sent; a year may enter with part of its months.
      var partial = await home.Session.Get<YearsReportDto>("reports/years?from=2024-11-17&to=2025-02-03");
      Assert.Equal([(2024, 2, 0.0201m), (2025, 2, 0.0201m)], partial.Years.Select(x => (x.Year, x.Months, x.Inflation!.Value)));
      Assert.Equal((0m, (decimal?)null), (partial.Years[1].Income, partial.Years[1].SavingsRate));
   }

   [Fact]
   public async Task Each_category_is_shown_as_a_share_of_the_income_of_every_year()
   {
      var home = await TwoYearsAsync();

      var report = await home.Session.Get<CategoryShareReportDto>("reports/category-share?from=2024-01-01&to=2025-12-31");

      Assert.Equal((EntryType.Expense, true, new IndexReferenceDto("IPCA", 2025, 12)), (report.Type, report.IndexAvailable, report.Reference));
      Assert.Equal([new YearIncomeExpenseDto(2024, 10_000m, 2_500m), new YearIncomeExpenseDto(2025, 20_000m, 4_300m)], report.Years);
      Assert.Equal(["Casa própria", "Lazer da família"], report.Categories.Select(x => x.Text));

      // Housing took 20% of the income in both years, though it doubled in money.
      var housing = report.Categories[0];
      Assert.Equal((home.Housing.Id, true, 6_000m), (housing.CategoryId, housing.HasChildren, housing.Total));
      Assert.Equal(
      [
         new CategoryYearDto(2024, 2_000m, 2_253.65m, 0.2m, 0.8m),
         new CategoryYearDto(2025, 4_000m, 4_000m, 0.2m, 0.9302m)
      ], housing.Years);
      Assert.Equal(
      [
         new CategoryYearDto(2024, 500m, 563.41m, 0.05m, 0.2m),
         new CategoryYearDto(2025, 300m, 303m, 0.015m, 0.0698m)
      ], report.Categories[1].Years);

      // One level down: the subcategories, and what was recorded directly on the parent.
      var inside = await home.Session.Get<CategoryShareReportDto>($"reports/category-share?from=2024-01-01&to=2025-12-31&categoryId={home.Housing.Id}");
      Assert.Equal((home.Housing.Id, "Casa própria"), (inside.ParentId, inside.ParentText));
      Assert.Equal([("Condomínio do prédio", 5_000m, false), ("Casa própria (direto)", 1_000m, false)], inside.Categories.Select(x => (x.Text, x.Total, x.HasChildren)));
      Assert.Equal([0.2m, 0.15m], inside.Categories[0].Years.Select(x => x.ShareOfIncome!.Value));

      // Income categories have no share of the expenses.
      var income = await home.Session.Get<CategoryShareReportDto>("reports/category-share?from=2024-01-01&to=2025-12-31&type=income");
      var uncategorised = Assert.Single(income.Categories);
      Assert.Equal(((long?)null, "Sem categoria", 30_000m), (uncategorised.CategoryId, uncategorised.Text, uncategorised.Total));
      Assert.All(uncategorised.Years, x => Assert.Equal(((decimal?)1m, (decimal?)null), (x.ShareOfIncome, x.ShareOfExpense)));

      await home.Session.Fail(HttpStatusCode.NotFound, HttpMethod.Get, "reports/category-share?from=2024-01-01&to=2025-12-31&categoryId=999999");
      await home.Session.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, "reports/category-share?from=2024-01-01&to=2025-12-31&type=outro");
   }

   [Fact]
   public async Task Two_periods_are_compared_category_by_category()
   {
      var home = await TwoYearsAsync();

      var report = await home.Session.Get<PeriodComparisonDto>("reports/compare?a.from=2024-12-01&a.to=2024-12-31&b.from=2025-11-01&b.to=2025-12-31");

      Assert.Equal(new PeriodTotalsDto(new DateOnly(2024, 12, 1), new DateOnly(2024, 12, 31), 1, 10_000m, 2_500m, 7_500m, 0.75m), report.A);
      Assert.Equal(new PeriodTotalsDto(new DateOnly(2025, 11, 1), new DateOnly(2025, 12, 31), 2, 20_000m, 4_300m, 15_700m, 0.785m), report.B);
      // Largest change first; the monthly figures make a month comparable with two.
      Assert.Equal(
      [
         new ComparedCategoryDto(null, "Sem categoria", EntryType.Income, false, 10_000m, 20_000m, 10_000m, 1m, 10_000m, 10_000m),
         new ComparedCategoryDto(home.Housing.Id, "Casa própria", EntryType.Expense, true, 2_000m, 4_000m, 2_000m, 1m, 2_000m, 2_000m),
         new ComparedCategoryDto(home.Leisure.Id, "Lazer da família", EntryType.Expense, false, 500m, 300m, -200m, -0.4m, 500m, 150m)
      ], report.Categories);

      var expenses = await home.Session.Get<PeriodComparisonDto>("reports/compare?a.from=2024-12-01&a.to=2024-12-31&b.from=2025-11-01&b.to=2025-12-31&type=expense");
      Assert.Equal(["Casa própria", "Lazer da família"], expenses.Categories.Select(x => x.Text));
      Assert.Equal(20_000m, expenses.B.Income);

      // Inside a category; what did not exist in the first period has no percentage.
      var inside = await home.Session.Get<PeriodComparisonDto>(
         $"reports/compare?a.from=2024-12-01&a.to=2024-12-31&b.from=2025-11-01&b.to=2025-12-31&categoryId={home.Housing.Id}");
      Assert.Equal(
         [("Casa própria (direto)", 0m, 1_000m, (decimal?)null), ("Condomínio do prédio", 2_000m, 3_000m, (decimal?)0.5m)],
         inside.Categories.Select(x => (x.Text, x.A, x.B, x.DeltaPercent)));

      await home.Session.Fail(HttpStatusCode.BadRequest, HttpMethod.Get, "reports/compare?a.from=2024-12-01&a.to=2024-12-31");
   }

   [Fact]
   public async Task Seasonality_says_what_each_month_of_the_year_usually_looks_like()
   {
      var home = await TwoYearsAsync();

      var report = await home.Session.Get<SeasonalityReportDto>("reports/seasonality?from=2024-01-01&to=2025-12-31");

      Assert.Equal(2, report.Years);
      Assert.Equal(Enumerable.Range(1, 12), report.Months.Select(x => x.Month));
      Assert.Equal(new SeasonalMonthDto(12, 2, 15_000m, 3_250m, 15_000m, 3_250m, 2_500m, 4_000m), report.Months[11]);
      Assert.Equal(new SeasonalMonthDto(11, 2, 0m, 150m, 0m, 150m, 0m, 300m), report.Months[10]);
      Assert.Equal(new SeasonalMonthDto(1, 2, 0m, 0m, 0m, 0m, 0m, 0m), report.Months[0]);

      // Thirteen months: only December happens twice.
      var short13 = await home.Session.Get<SeasonalityReportDto>("reports/seasonality?from=2024-12-01&to=2025-12-31");
      Assert.Equal((2, 2, 1), (short13.Years, short13.Months[11].Samples, short13.Months[0].Samples));
   }

   [Fact]
   public async Task What_shows_up_almost_every_month_is_the_floor_of_the_budget()
   {
      var ana = await api.RegisterAsync();
      var bank = await ana.Account("Banco");
      var housing = await ana.Category("Casa própria");
      for (var month = 1; month <= 6; month++)
      {
         await ana.Income(bank.Id, 5_000m, new DateOnly(2025, month, 5), "Salário mensal", paid: true);
         // Written in another case once: it is still the same bill.
         await ana.Expense(bank.Id, 1_500m, new DateOnly(2025, month, 5), month == 3 ? "ALUGUEL DO APÊ" : "Aluguel do apê", housing.Id, paid: true);
         if (month <= 5) await ana.Expense(bank.Id, month == 5 ? 120m : 100m, new DateOnly(2025, month, 12), "Internet fibra", paid: true);
         if (month <= 2) await ana.Expense(bank.Id, 80m, new DateOnly(2025, month, 20), "Cinema", paid: true);
      }
      await ana.Expense(bank.Id, 1_500m, new DateOnly(2025, 7, 5), "Aluguel do apê", housing.Id, paid: true);
      await ana.Post<TransferDto>("transfers", new TransferInput(bank.Id, (await ana.Account("Reserva", AccountType.Investment)).Id, 700m, new DateOnly(2025, 6, 6)));

      // The six full months before July.
      var report = await ana.Get<RecurringReportDto>("reports/recurring?months=6&minMonths=5&to=2025-07-15");

      Assert.Equal((new DateOnly(2025, 1, 1), new DateOnly(2025, 6, 30), 6, 5), (report.From, report.To, report.Months, report.MinMonths));
      Assert.Equal((1_586.67m, 5_000m), (report.MonthlyExpense, report.MonthlyIncome));
      Assert.Equal(
      [
         // Each bill against the prices of the months it went through: 1% a month in the tests.
         new RecurringItemDto(EntryType.Income, "Salário mensal", null, null, 6, 5_000m, 30_000m, 5_000m, new DateOnly(2025, 6, 5),
            5_000m, new DateOnly(2025, 1, 5), 0m, 0.0510m),
         new RecurringItemDto(EntryType.Expense, "Aluguel do apê", housing.Id, "Casa própria", 6, 1_500m, 9_000m, 1_500m, new DateOnly(2025, 6, 5),
            1_500m, new DateOnly(2025, 1, 5), 0m, 0.0510m),
         // The internet went up 20% in four months in which prices rose 4%.
         new RecurringItemDto(EntryType.Expense, "Internet fibra", null, null, 5, 86.67m, 520m, 120m, new DateOnly(2025, 5, 12),
            100m, new DateOnly(2025, 1, 12), 0.2m, 0.0406m)
      ], report.Items);
      Assert.Equal("IPCA", report.PriceIndex);

      // What a bill would have to rise to follow the prices of the last twelve months.
      var inflation = await ana.Get<InflationDto>("reports/inflation?months=12");
      Assert.Equal((true, 12, 0.1268m, new IndexReferenceDto("IPCA", 2025, 12)), (inflation.IndexAvailable, inflation.Months, inflation.Rate, inflation.Reference));

      // Asking for every month leaves the internet out; the limits are kept sane.
      var strict = await ana.Get<RecurringReportDto>("reports/recurring?months=6&minMonths=99&to=2025-07-15");
      Assert.Equal(6, strict.MinMonths);
      Assert.Equal(["Salário mensal", "Aluguel do apê"], strict.Items.Select(x => x.Text));
   }

   [Fact]
   public async Task The_yield_of_the_investments_is_measured_against_the_interbank_rate()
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

      Assert.Equal((true, "CDI"), (report.IndexAvailable, report.Index));
      Assert.Equal([new AccountReferenceDto(bonds.Id, "Tesouro")], report.Accounts);
      Assert.Equal(
      [
         // The money arrived by transfer: a balance, no yield.
         new YieldYearDto(2024, 1, 0m, 10_000m, 0m, 0.005m, 0m),
         // 140 over an average of 10,096.67 held at the end of each month; 0.5% a month for three months is 1.51%.
         new YieldYearDto(2025, 3, 140m, 10_096.67m, 0.0139m, 0.0151m, 0.9205m)
      ], report.Years);

      // Before there was any money, there is no rate to speak of.
      var before = await ana.Get<YieldReportDto>("reports/yield?from=2024-01-01&to=2024-06-30");
      Assert.Equal((0m, 0m, (decimal?)null, (decimal?)0.0304m, (decimal?)null), (before.Years[0].Yield, before.Years[0].AverageBalance, before.Years[0].Rate, before.Years[0].Reference, before.Years[0].PercentOfReference));
   }

   [Fact]
   public async Task Without_the_index_source_every_report_still_answers_only_without_the_corrected_amounts()
   {
      var home = await TwoYearsAsync();
      try
      {
         api.Indices.Unreachable = true;
         await api.ForgetIndicesAsync();

         var years = await home.Session.Get<YearsReportDto>("reports/years?from=2024-01-01&to=2025-12-31");
         Assert.False(years.IndexAvailable);
         Assert.Null(years.Reference);
         Assert.Equal([(10_000m, 2_500m), (20_000m, 4_300m)], years.Years.Select(x => (x.Income, x.Expense)));
         Assert.All(years.Years, x => Assert.Equal(((decimal?)null, (RealAmountsDto?)null), (x.Inflation, x.Real)));

         var share = await home.Session.Get<CategoryShareReportDto>("reports/category-share?from=2024-01-01&to=2025-12-31");
         Assert.False(share.IndexAvailable);
         Assert.Equal((2_000m, (decimal?)null, (decimal?)0.2m), (share.Categories[0].Years[0].Amount, share.Categories[0].Years[0].Real, share.Categories[0].Years[0].ShareOfIncome));

         var yields = await home.Session.Get<YieldReportDto>("reports/yield?from=2025-01-01&to=2025-12-31");
         Assert.False(yields.IndexAvailable);
         Assert.Null(yields.Years[0].Reference);

         // The source is back, but it is not asked again right after a failure.
         api.Indices.Unreachable = false;
         var calls = api.Indices.Calls;
         Assert.False((await home.Session.Get<YearsReportDto>("reports/years?from=2024-01-01&to=2025-12-31")).IndexAvailable);
         Assert.Equal(calls, api.Indices.Calls);
      }
      finally
      {
         api.Indices.Unreachable = false;
         await api.ForgetIndicesAsync();
      }

      // Once it is time to try again, the indices are fetched and kept.
      var again = await home.Session.Get<YearsReportDto>("reports/years?from=2024-01-01&to=2025-12-31");
      Assert.True(again.IndexAvailable);
      // Each index is fetched when a report first needs it: the prices now, the reference rate with the yields.
      Assert.Equal(72, await api.QueryScalarAsync<int>("SELECT COUNT(*) FROM IndexRates"));
      Assert.True((await home.Session.Get<YieldReportDto>("reports/yield?from=2025-01-01&to=2025-12-31")).IndexAvailable);
      Assert.Equal(144, await api.QueryScalarAsync<int>("SELECT COUNT(*) FROM IndexRates"));
   }

   [Fact]
   public async Task The_indices_are_those_of_the_currency_the_workspace_is_kept_in()
   {
      var home = await TwoYearsAsync();
      const string years = "reports/years?from=2024-01-01&to=2025-12-31";
      Assert.Equal("IPCA", (await home.Session.Get<YearsReportDto>(years)).Reference?.Index);

      // Nothing here knows the indices of the euro: the report answers without the corrected amounts,
      // instead of correcting euros by the inflation of another country. No source is asked.
      var calls = api.Indices.Calls;
      await home.Session.Call(HttpMethod.Put, "workspace", new WorkspaceRequest(home.Session.User.Workspace.Name, "EUR"));
      var inEuros = await home.Session.Get<YearsReportDto>(years);
      Assert.Equal((false, (IndexReferenceDto?)null), (inEuros.IndexAvailable, inEuros.Reference));
      Assert.All(inEuros.Years, x => Assert.Equal(((decimal?)null, (RealAmountsDto?)null), (x.Inflation, x.Real)));
      Assert.Equal([(10_000m, 2_500m), (20_000m, 4_300m)], inEuros.Years.Select(x => (x.Income, x.Expense)));
      var yields = await home.Session.Get<YieldReportDto>("reports/yield?from=2025-01-01&to=2025-12-31");
      Assert.Equal((false, (string?)null), (yields.IndexAvailable, yields.Index));
      Assert.Null((await home.Session.Get<NetWorthReportDto>("reports/net-worth?from=2024-12-01&to=2025-12-31")).PriceIndex);
      Assert.Equal(calls, api.Indices.Calls);

      await home.Session.Call(HttpMethod.Put, "workspace", new WorkspaceRequest(home.Session.User.Workspace.Name, "brl"));
      Assert.True((await home.Session.Get<YearsReportDto>(years)).IndexAvailable);
      Assert.Equal("IPCA", (await home.Session.Get<NetWorthReportDto>("reports/net-worth?from=2024-12-01&to=2025-12-31")).PriceIndex);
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
