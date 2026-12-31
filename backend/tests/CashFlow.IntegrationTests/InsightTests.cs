using CashFlow.Application.Accounts;
using CashFlow.Application.Budgets;
using CashFlow.Application.Entries;
using CashFlow.Application.Insights;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;
using Microsoft.Data.SqlClient;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class InsightTests(ApiFactory api)
{
   private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);
   private static readonly DateOnly ThisMonth = new(Today.Year, Today.Month, 1);

   [Fact]
   public async Task Ceilings_inherited_from_the_previous_version_stay_when_one_of_them_is_changed()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var school = await ana.Category("Escola");
      var market = await ana.Category("Feira");
      var gym = await ana.Category("Academia");
      // The previous version kept a ceiling per description; an entry of each gives the descriptions to hang them on.
      var entries = new[]
      {
         await ana.Expense(account.Id, 300m, ThisMonth, "Mensalidade", school.Id, paid: true),
         await ana.Expense(account.Id, 200m, ThisMonth, "Verduras", market.Id, paid: true),
         await ana.Expense(account.Id, 90m, ThisMonth, "Musculação", gym.Id, paid: true),
      };
      foreach (var (entry, value) in entries.Zip([250m, 180m, 100m]))
         await api.ExecuteAsync(
            "INSERT INTO v6_dataBudget (ResourceID, PatternID, Value, RowStatus, RowDate) SELECT ResourceID, PatternID, @value, 1, GETUTCDATE() FROM v6_dataEntries WHERE EntryID = @id",
            new SqlParameter("@value", value), new SqlParameter("@id", entry.Id));

      async Task<Dictionary<long, (decimal Budget, string Source)>> Ceilings() =>
         (await ana.Get<BudgetDto>($"budgets?year={ThisMonth.Year}&month={ThisMonth.Month}")).Lines
            .Where(x => x.Source != "none").ToDictionary(x => x.CategoryId, x => (x.Budget, x.Source));

      var inherited = await Ceilings();
      Assert.Equal([(250m, "legacy"), (180m, "legacy"), (100m, "legacy")], new[] { school, market, gym }.Select(x => inherited[x.Id]));

      // Changing one of them changes that one: the others are still there, and the total counts them all.
      await ana.Call(HttpMethod.Put, $"budgets/{school.Id}", new { value = 270m });
      var changed = await Ceilings();
      Assert.Equal([(270m, "category"), (180m, "legacy"), (100m, "legacy")], new[] { school, market, gym }.Select(x => changed[x.Id]));
      Assert.Equal(550m, (await ana.Get<BudgetDto>($"budgets?year={ThisMonth.Year}&month={ThisMonth.Month}")).Budget);
      Assert.Equal(3, (await ana.Get<BudgetReportDto>($"reports/budget?from={ThisMonth:yyyy-MM-dd}&to={ThisMonth.AddMonths(1).AddDays(-1):yyyy-MM-dd}")).Lines.Count);

      // An inherited ceiling taken off stays off, and so does the one that had been changed.
      await ana.Call(HttpMethod.Put, $"budgets/{market.Id}", new { value = (decimal?)null });
      await ana.Call(HttpMethod.Put, $"budgets/{school.Id}", new { value = (decimal?)null });
      Assert.Equal([gym.Id], (await Ceilings()).Keys);
      // And it can be given one again.
      await ana.Call(HttpMethod.Put, $"budgets/{market.Id}", new { value = 150m });
      Assert.Equal((150m, "category"), (await Ceilings())[market.Id]);
   }

   [Fact]
   public async Task The_dashboard_summarises_the_month_without_counting_transfers()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var savings = await ana.Account("Reserva", AccountType.Investment);
      var housing = await ana.Category("Casa");
      var rent = await ana.Category("Aluguel do apê", parentId: housing.Id);
      await ana.Income(checking.Id, 4000m, ThisMonth, paid: true);
      await ana.Expense(checking.Id, 1500m, ThisMonth, "Aluguel", rent.Id, paid: true);
      await ana.Expense(checking.Id, 500m, ThisMonth, "Mercado");
      await ana.Post<TransferDto>("transfers", new TransferInput(checking.Id, savings.Id, 1000m, ThisMonth));

      var dashboard = await ana.Get<MonthInsightsDto>("insights/month");

      Assert.Equal((4000m, 2000m, 2000m), (dashboard.Kpis.Income, dashboard.Kpis.Expense, dashboard.Kpis.Net));
      Assert.Equal((2500m, 2000m, 500m), (dashboard.Kpis.Balance, dashboard.Kpis.ProjectedBalance, dashboard.Kpis.PendingExpense));
      Assert.Equal(1000m, dashboard.Accounts.Single(x => x.Id == savings.Id).Balance);
      Assert.Equal(12, dashboard.Cashflow.Count);
      Assert.Equal(2000m, dashboard.Cashflow[^1].Expense);

      // Expenses roll up to the top-level category; what has none is shown as such.
      Assert.Equal([("Casa", 1500m, 0.75m), ("Sem categoria", 500m, 0.25m)], dashboard.TopExpenses.Select(x => (x.Text, x.Total, x.Share)));
      Assert.Contains(dashboard.Insights, x => x.Kind == "uncategorized");
   }

   [Fact]
   public async Task Overdue_bills_are_called_out()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      await ana.Expense(account.Id, 320m, Today.AddDays(-10), "Condomínio atrasado");
      await ana.Expense(account.Id, 80m, Today.AddDays(3), "Internet a vencer");
      await ana.Expense(account.Id, 999m, Today.AddDays(60), "Longe demais");

      var dashboard = await ana.Get<MonthInsightsDto>("insights/month");

      Assert.Equal((1, 320m, 80m), (dashboard.Bills.OverdueCount, dashboard.Bills.OverdueTotal, dashboard.Bills.UpcomingExpense));
      Assert.Equal(["Condomínio atrasado", "Internet a vencer"], dashboard.Bills.Items.Select(x => x.Text));
      Assert.True(dashboard.Bills.Items[0].Overdue);
      Assert.Contains(dashboard.Insights, x => x.Kind == "overdue" && x.Severity == "critical");
   }

   [Fact]
   public async Task The_category_report_opens_one_level_at_a_time()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var car = await ana.Category("Carro");
      var fuel = await ana.Category("Gasolina", parentId: car.Id);
      var repair = await ana.Category("Oficina", parentId: car.Id);
      var pets = await ana.Category("Pets");
      await ana.Expense(account.Id, 300m, new DateOnly(2026, 1, 10), "Posto", fuel.Id, paid: true);
      await ana.Expense(account.Id, 100m, new DateOnly(2026, 2, 10), "Posto", fuel.Id, paid: true);
      await ana.Expense(account.Id, 500m, new DateOnly(2026, 2, 12), "Revisão", repair.Id, paid: true);
      await ana.Expense(account.Id, 50m, new DateOnly(2026, 2, 15), "IPVA parcela", car.Id, paid: true);
      await ana.Expense(account.Id, 50m, new DateOnly(2026, 1, 20), "Ração", pets.Id, paid: true);

      var top = await ana.Get<CategoryReportDto>("reports/categories?from=2026-01-01&to=2026-02-28");
      Assert.Equal(1000m, top.Total);
      Assert.Equal([("Carro", 950m, true, 0.95m), ("Pets", 50m, false, 1m)], top.Items.Select(x => (x.Text, x.Total, x.HasChildren, x.CumulativeShare)));
      Assert.Equal([300m, 650m], top.Items[0].Monthly);
      Assert.Equal(475m, top.Items[0].MonthlyAverage);

      var inside = await ana.Get<CategoryReportDto>($"reports/categories?from=2026-01-01&to=2026-02-28&parentId={car.Id}");
      Assert.Equal([("Oficina", 500m), ("Gasolina", 400m), ("Carro (direto)", 50m)], inside.Items.Select(x => (x.Text, x.Total)));

      var income = await ana.Get<CategoryReportDto>("reports/categories?from=2026-01-01&to=2026-02-28&type=income");
      Assert.Empty(income.Items);
   }

   [Fact]
   public async Task The_budget_compares_the_ceiling_of_a_category_with_what_was_spent_below_it()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var food = await ana.Category("Comer");
      var market = await ana.Category("Supermercado", parentId: food.Id);
      await ana.Expense(account.Id, 450m, ThisMonth, "Compra do mês", market.Id, paid: true);
      await ana.Expense(account.Id, 150m, ThisMonth, "Pizza", food.Id, paid: true);
      await ana.Expense(account.Id, 300m, ThisMonth.AddMonths(-1), "Compra anterior", market.Id, paid: true);
      // Paid once a year: the average spreads it over the twelve months it provides for.
      await ana.Expense(account.Id, 300m, ThisMonth.AddMonths(-12), "Compra do ano", market.Id, paid: true);
      await ana.Expense(account.Id, 900m, ThisMonth.AddMonths(-13), "Antes do ano", market.Id, paid: true);
      var leisure = await ana.Category("Passeios");
      await ana.Expense(account.Id, 80m, ThisMonth, "Cinema", leisure.Id, paid: true);

      await ana.Call(HttpMethod.Put, $"budgets/{food.Id}", new { value = 500m });
      await ana.Call(HttpMethod.Put, $"budgets/{market.Id}", new { value = 400m });

      var budget = await ana.Get<BudgetDto>($"budgets?year={ThisMonth.Year}&month={ThisMonth.Month}");
      var foodLine = budget.Lines.Single(x => x.CategoryId == food.Id);
      Assert.Equal((500m, 600m, -100m, 1.2m, 50m, "category"), (foodLine.Budget, foodLine.Spent, foodLine.Remaining, foodLine.Ratio, foodLine.Average, foodLine.Source));
      // The budget of the subcategory details the one above it; the total counts the money once.
      Assert.Equal((500m, 600m), (budget.Budget, budget.Spent));
      // Over two months each ceiling counts twice, against everything spent in both.
      var twoMonths = await ana.Get<BudgetDto>($"budgets/period?from={ThisMonth.AddMonths(-1):yyyy-MM-dd}&to={ThisMonth.AddMonths(1).AddDays(-1):yyyy-MM-dd}");
      Assert.Equal((2, 1000m, 900m), (twoMonths.Months, twoMonths.Budget, twoMonths.Spent));
      Assert.Equal(1, (await ana.Get<BudgetDto>($"budgets/period?from={ThisMonth:yyyy-MM-dd}&to={ThisMonth.AddDays(9):yyyy-MM-dd}")).Months);

      var dashboard = await ana.Get<MonthInsightsDto>("insights/month");
      Assert.Equal(2, dashboard.Budget!.OverBudget);
      Assert.Contains(dashboard.Insights, x => x.Kind == "over-budget");

      // The home says it in one line: how much of the ceilings went, and who went past, the largest excess first.
      var home = (await ana.Get<DashboardDto>("dashboard")).Budget!;
      Assert.Equal((500m, 600m, 1.2m), (home.Budget, home.Spent, home.Ratio));
      Assert.Equal([(food.Id, 500m, 600m), (market.Id, 400m, 450m)], home.Over.Select(x => (x.CategoryId, x.Budget, x.Spent)));

      // The same ceilings against each month of a period.
      var lastMonth = ThisMonth.AddMonths(-1);
      var report = await ana.Get<BudgetReportDto>($"reports/budget?from={lastMonth:yyyy-MM-dd}&to={ThisMonth:yyyy-MM-dd}");
      Assert.Equal([(lastMonth.Year, lastMonth.Month), (ThisMonth.Year, ThisMonth.Month)], report.Months.Select(x => (x.Year, x.Month)));
      Assert.Equal((500m, 450m, 1, 100m), (report.Budget, report.Average, report.MonthsOver, report.Excess));
      Assert.Equal([300m, 600m], report.Monthly);
      var (foodHistory, marketHistory) = (report.Lines.Single(x => x.CategoryId == food.Id), report.Lines.Single(x => x.CategoryId == market.Id));
      Assert.Equal((500m, 450m, 1, 100m, true), (foodHistory.Budget, foodHistory.Average, foodHistory.MonthsOver, foodHistory.Excess, foodHistory.Counted));
      Assert.Equal([300m, 600m], foodHistory.Monthly);
      // A ceiling inside another one is a detail of it: shown, and left out of the totals.
      Assert.Equal((400m, 375m, 1, 50m, false), (marketHistory.Budget, marketHistory.Average, marketHistory.MonthsOver, marketHistory.Excess, marketHistory.Counted));
      Assert.Equal([300m, 450m], marketHistory.Monthly);
      // What no ceiling covers is told apart: it is the spending nobody planned.
      var unplanned = Assert.Single(report.Unplanned);
      Assert.Equal((leisure.Id, "Passeios", 80m), (unplanned.CategoryId, unplanned.CategoryText, unplanned.Total));
      Assert.Equal([0m, 80m], unplanned.Monthly);

      await ana.Call(HttpMethod.Put, $"budgets/{market.Id}", new { value = (decimal?)null });
      Assert.DoesNotContain((await ana.Get<BudgetDto>($"budgets?year={ThisMonth.Year}&month={ThisMonth.Month}")).Lines, x => x.CategoryId == market.Id);
   }

   [Fact]
   public async Task Net_worth_counts_the_accounts_in_use_like_the_dashboard_does()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var closed = await ana.Account("Poupança antiga", AccountType.Investment);
      await ana.Income(checking.Id, 3000m, ThisMonth, paid: true);
      await ana.Income(closed.Id, 500m, ThisMonth, paid: true);
      await ana.Call(HttpMethod.Put, $"accounts/{closed.Id}", new AccountInput("Poupança antiga", AccountType.Investment, Active: false));

      var netWorth = await ana.Get<NetWorthReportDto>($"reports/net-worth?from={ThisMonth:yyyy-MM-dd}&to={ThisMonth:yyyy-MM-dd}");
      var dashboard = await ana.Get<MonthInsightsDto>("insights/month");

      Assert.Equal(3000m, netWorth.Months[^1].Balance);
      Assert.Equal(dashboard.Kpis.Balance, netWorth.Months[^1].Balance);
      Assert.Equal(AccountType.Bank, netWorth.Months[^1].ByType.Single(x => x.Balance != 0).Type);
   }

   [Fact]
   public async Task Net_worth_says_where_the_money_is_and_how_each_account_changed()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var savings = await ana.Account("Reserva", AccountType.Investment);
      await ana.Account("Nunca usada");
      await ana.Income(account.Id, 1000m, new DateOnly(2025, 10, 5), paid: true);
      await ana.Income(account.Id, 500m, new DateOnly(2025, 11, 5), paid: true);
      await ana.Expense(account.Id, 200m, new DateOnly(2025, 11, 20), "Mercado", paid: true);
      await ana.Expense(account.Id, 50m, new DateOnly(2025, 12, 20), "Ainda não pago");
      await ana.Post<TransferDto>("transfers", new TransferInput(account.Id, savings.Id, 300m, new DateOnly(2025, 12, 1)));

      var report = await ana.Get<NetWorthReportDto>("reports/net-worth?from=2025-11-01&to=2025-12-31");

      // Money moved between the person's own accounts changes where it is, not how much; what is not paid has not moved yet.
      Assert.Equal([1300m, 1300m], report.Months.Select(x => x.Balance));
      Assert.Equal((1000m, 300m), (report.Opening, report.Change));
      Assert.Equal([("Conta", 1000m, 1000m), ("Reserva", 0m, 300m)], report.Accounts.Select(x => (x.Text, x.Opening, x.Balance)));
   }

   [Fact]
   public async Task Cash_flow_net_worth_and_commitments_tell_past_present_and_future()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var category = await ana.Category("Financiamento");
      await ana.Income(account.Id, 3000m, new DateOnly(2025, 11, 5), paid: true);
      await ana.Expense(account.Id, 1000m, new DateOnly(2025, 12, 5), "Viagem", paid: true);
      await ana.Expense(account.Id, 200m, ThisMonth.AddDays(20), "Parcela do carro", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 4));
      await ana.Expense(account.Id, 100m, ThisMonth.AddDays(20), "Academia", category.Id, recurrence: new RecurrenceInput(RecurrenceType.Monthly, 0));

      var cashflow = await ana.Get<CashflowReportDto>("reports/cashflow?from=2025-11-01&to=2025-12-31");
      Assert.Equal([(3000m, 0m, 3000m), (0m, 1000m, 2000m)], cashflow.Months.Select(x => (x.Income, x.Expense, x.Accumulated)));
      Assert.Equal((2000m, 1500m, 500m), (cashflow.Net, cashflow.AverageIncome, cashflow.AverageExpense));
      Assert.Equal((0m, 3000m, 2000m), (cashflow.OpeningBalance, cashflow.Months[0].Balance, cashflow.Months[1].Balance));
      // A period that starts later does not start from nothing: the balance carries what came before it.
      var december = await ana.Get<CashflowReportDto>("reports/cashflow?from=2025-12-01&to=2025-12-31");
      Assert.Equal((3000m, -1000m, 2000m), (december.OpeningBalance, december.Months[0].Accumulated, december.Months[0].Balance));
      // An account taken out of use leaves every figure, as in the net worth and on the home screen:
      // neither what it holds nor what was earned there is counted.
      var closed = await ana.Account("Conta encerrada");
      await ana.Income(closed.Id, 700m, new DateOnly(2025, 11, 10), paid: true);
      await ana.Call(HttpMethod.Put, $"accounts/{closed.Id}", new AccountInput("Conta encerrada", AccountType.Bank, Active: false));
      var withClosed = await ana.Get<CashflowReportDto>("reports/cashflow?from=2025-11-01&to=2025-12-31");
      Assert.Equal([(3000m, 3000m), (0m, 2000m)], withClosed.Months.Select(x => (x.Income, x.Balance)));

      var netWorth = await ana.Get<NetWorthReportDto>("reports/net-worth?from=2025-10-01&to=2025-12-31");
      Assert.Equal([0m, 3000m, 2000m], netWorth.Months.Select(x => x.Balance));
      Assert.Equal(2000m, netWorth.Change);
      Assert.Equal(AccountType.Bank, netWorth.Months[^1].ByType.Single().Type);

      var commitments = await ana.Get<CommitmentsDto>("reports/commitments?months=6");
      Assert.Equal(6, commitments.Months.Count);
      Assert.Equal((200m, 100m), (commitments.Months[0].Installments, commitments.Months[0].Fixed));
      Assert.Equal(800m, commitments.InstallmentsRemaining);
      Assert.Equal(0m, commitments.Months[4].Installments);
      Assert.Equal(100m, commitments.Months[5].Fixed);
      // Between two dates the months are those the dates touch, wherever they start.
      var later = ThisMonth.AddMonths(2);
      var between = await ana.Get<CommitmentsDto>($"reports/commitments?from={later:yyyy-MM-dd}&to={later.AddMonths(3).AddDays(-1):yyyy-MM-dd}");
      Assert.Equal(3, between.Months.Count);
      Assert.Equal((later.Year, later.Month), (between.Months[0].Year, between.Months[0].Month));
      Assert.Equal([200m, 200m, 0m], between.Months.Select(x => x.Installments));
      Assert.Equal(400m, between.InstallmentsRemaining);
   }
}
