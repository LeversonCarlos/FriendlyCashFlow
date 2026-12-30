using System.Net;
using CashFlow.Application.Accounts;
using CashFlow.Application.Entries;
using CashFlow.Application.Insights;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;

namespace CashFlow.IntegrationTests;

/// <summary>The month statement of some accounts together, and the figures of the home screen.</summary>
[Collection(ApiCollection.Name)]
public class MonthAndDashboardTests(ApiFactory api)
{
   private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);
   private static readonly DateOnly ThisMonth = new(Today.Year, Today.Month, 1);

   [Fact]
   public async Task The_month_statement_of_some_accounts_together_has_the_balances_of_that_set()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var savings = await ana.Account("Reserva", AccountType.Investment);
      // Every new workspace starts with a wallet.
      var wallet = (await ana.Get<List<AccountDto>>("accounts")).Single(x => x.Type == AccountType.General);
      await ana.Income(wallet.Id, 70m, new DateOnly(2026, 5, 10), "Troco", paid: true);
      await ana.Income(checking.Id, 1000m, new DateOnly(2026, 6, 5), paid: true);
      await ana.Expense(savings.Id, 200m, new DateOnly(2026, 6, 10), "Taxa de custódia");
      await ana.Expense(wallet.Id, 50m, new DateOnly(2026, 6, 12), "Feira", paid: true);
      await ana.Post<TransferDto>("transfers", new TransferInput(checking.Id, savings.Id, 300m, new DateOnly(2026, 6, 15)));
      await ana.Post<TransferDto>("transfers", new TransferInput(checking.Id, wallet.Id, 100m, new DateOnly(2026, 6, 20)));

      // Two accounts: the transfer between them is neutral; the one that leaves the pair is money out.
      var pair = await ana.Get<MonthFlowDto>($"entries/month?year=2026&month=6&accountIds={checking.Id}&accountIds={savings.Id}");
      Assert.Equal([checking.Id, savings.Id], pair.AccountIds);
      Assert.Null(pair.AccountId);
      Assert.Equal(5, pair.Entries.Count);
      Assert.Equal((0m, 1000m, 300m, 0m, 200m), (pair.OpeningBalance, pair.Income, pair.Expense, pair.PendingIncome, pair.PendingExpense));
      Assert.Equal((900m, 700m), (pair.ClosingBalance, pair.ProjectedBalance));
      Assert.Equal((700m, 900m), (pair.Entries[^1].Balance, pair.Entries[^1].PaidBalance));

      // One account, either way of asking: every transfer crosses the selection.
      var one = await ana.Get<MonthFlowDto>($"entries/month?year=2026&month=6&accountIds={wallet.Id}");
      Assert.Equal((wallet.Id, 70m, 100m, 50m, 120m), (one.AccountId, one.OpeningBalance, one.Income, one.Expense, one.ClosingBalance));
      var legacy = await ana.Month(new DateOnly(2026, 6, 1), wallet.Id);
      Assert.Equal((one.AccountId, one.ClosingBalance, one.Entries.Count), (legacy.AccountId, legacy.ClosingBalance, legacy.Entries.Count));

      // Every account: transfers only move money around.
      var all = await ana.Month(new DateOnly(2026, 6, 1));
      Assert.Empty(all.AccountIds);
      Assert.Equal((70m, 1000m, 250m, 1020m, 820m), (all.OpeningBalance, all.Income, all.Expense, all.ClosingBalance, all.ProjectedBalance));

      // Any period follows the same rules: a month asked by its two days is that month, and two
      // months together open where the first of them opens.
      var june = await ana.Get<MonthFlowDto>("entries/period?from=2026-06-01&to=2026-06-30");
      Assert.Equal((all.OpeningBalance, all.Income, all.Expense, all.ClosingBalance, all.Entries.Count), (june.OpeningBalance, june.Income, june.Expense, june.ClosingBalance, june.Entries.Count));
      var twoMonths = await ana.Get<MonthFlowDto>("entries/period?from=2026-05-01&to=2026-06-30");
      Assert.Equal((new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 30)), (twoMonths.From, twoMonths.To));
      Assert.Equal((0m, 1070m, 250m, 1020m, 820m), (twoMonths.OpeningBalance, twoMonths.Income, twoMonths.Expense, twoMonths.ClosingBalance, twoMonths.ProjectedBalance));
      Assert.Equal(all.Entries.Count + 1, twoMonths.Entries.Count);
      // Loose days cut the period where they say, and two days given backwards are put in order.
      var days = await ana.Get<MonthFlowDto>($"entries/period?from=2026-06-20&to=2026-06-11&accountIds={wallet.Id}");
      Assert.Equal((new DateOnly(2026, 6, 11), new DateOnly(2026, 6, 20)), (days.From, days.To));
      Assert.Equal((70m, 100m, 50m, 120m), (days.OpeningBalance, days.Income, days.Expense, days.ClosingBalance));

      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/period?from=2026-06-01&to=2026-06-30&accountIds=999999");
      await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/month?year=2026&month=6&accountIds={checking.Id}&accountIds=999999");
      var bia = await api.RegisterAsync("Bia");
      await bia.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/month?year=2026&month=6&accountIds={checking.Id}");
   }

   [Fact]
   public async Task The_month_statement_keeps_the_entries_of_an_account_taken_out_of_use()
   {
      var ana = await api.RegisterAsync();
      var checking = await ana.Account("Corrente");
      var old = await ana.Account("Conta antiga");
      await ana.Income(checking.Id, 1000m, new DateOnly(2026, 6, 5), paid: true);
      await ana.Expense(old.Id, 280m, new DateOnly(2026, 6, 20), "Assinatura", paid: true);
      await ana.Call(HttpMethod.Put, $"accounts/{old.Id}", new AccountInput("Conta antiga", AccountType.Bank, Active: false));

      // The entry is still there, marked, and the filters count what is listed.
      var month = await ana.Get<MonthFlowDto>("entries/month?year=2026&month=6");
      Assert.Equal(["Salário", "Assinatura"], month.Entries.Select(x => x.Text));
      Assert.Equal([true, false], month.Entries.Select(x => x.AccountActive));
      var counts = await ana.Get<EntryFacets>("entries/facets?from=2026-06-01&to=2026-06-30");
      Assert.Equal(month.Entries.Count, counts.Texts.Sum(x => x.Count));

      // Every figure is of the accounts in use, here, on the home screen and in the reports: the old account moves none.
      Assert.Equal((1000m, 0m), (month.Income, month.Expense));
      Assert.Equal((1000m, 1000m), (month.Entries[^1].Balance, month.ClosingBalance));
      var dashboard = await ana.Get<DashboardDto>("dashboard");
      Assert.DoesNotContain(dashboard.Accounts, x => x.Id == old.Id);
      var cashflow = await ana.Get<CashflowReportDto>("reports/cashflow?from=2026-06-01&to=2026-06-30");
      Assert.Equal((1000m, 0m), (cashflow.Months[0].Income, cashflow.Months[0].Expense));
      var spent = await ana.Get<CategoryReportDto>("reports/categories?from=2026-06-01&to=2026-06-30");
      Assert.Equal(0m, spent.Total);

      // Asked for by name, it is a statement like any other.
      var alone = await ana.Get<MonthFlowDto>($"entries/month?year=2026&month=6&accountIds={old.Id}");
      Assert.Equal((-280m, -280m), (Assert.Single(alone.Entries).Balance, alone.ClosingBalance));
      Assert.Equal(280m, alone.Expense);

      // A reading that asks for it counts the old account too, in that reading alone: nothing kept changes.
      var counted = await ana.Get<MonthFlowDto>("entries/month?year=2026&month=6&includeInactive=true");
      Assert.Equal((1000m, 280m, 720m), (counted.Income, counted.Expense, counted.ClosingBalance));
      Assert.Equal([true, false], counted.Entries.Select(x => x.AccountActive));
      Assert.Contains((await ana.Get<DashboardDto>("dashboard?includeInactive=true")).Accounts, x => x.Id == old.Id);
      var all = await ana.Get<CashflowReportDto>("reports/cashflow?from=2026-06-01&to=2026-06-30&includeInactive=true");
      Assert.Equal((1000m, 280m, 720m), (all.Months[0].Income, all.Months[0].Expense, all.Months[0].Balance));
      Assert.Equal(280m, (await ana.Get<CategoryReportDto>("reports/categories?from=2026-06-01&to=2026-06-30&includeInactive=true")).Total);
      Assert.Equal(1000m, (await ana.Get<MonthFlowDto>("entries/month?year=2026&month=6")).ClosingBalance);
   }

   [Fact]
   public async Task The_dashboard_says_what_there_is_today_what_is_open_and_where_the_month_ends()
   {
      var ana = await api.RegisterAsync();
      // Every new workspace starts with a wallet and a checking account.
      var seeded = await ana.Get<List<AccountDto>>("accounts");
      var (wallet, checking) = (seeded.Single(x => x.Type == AccountType.General), seeded.Single(x => x.Type == AccountType.Bank));
      var savings = await ana.Account("Reserva", AccountType.Investment);
      await ana.Post<AccountDto>("accounts", new AccountInput("Conta encerrada", AccountType.Bank, Active: false));
      var twoMonthsAgo = ThisMonth.AddMonths(-2);
      var endOfMonth = ThisMonth.AddMonths(1).AddDays(-1);

      await ana.Income(checking.Id, 4000m, ThisMonth, paid: true);
      await ana.Expense(checking.Id, 1500m, ThisMonth, "Aluguel", paid: true);
      await ana.Post<TransferDto>("transfers", new TransferInput(checking.Id, savings.Id, 1000m, ThisMonth));
      var late = await ana.Expense(checking.Id, 320m, twoMonthsAgo.AddDays(4), "Condomínio atrasado");
      var internet = await ana.Expense(checking.Id, 80m, Today, "Internet");
      var market = await ana.Expense(wallet.Id, 60m, endOfMonth, "Feira");
      var nextMonth = await ana.Expense(checking.Id, 999m, ThisMonth.AddMonths(1).AddDays(14), "Seguro do mês que vem");

      var dashboard = await ana.Get<DashboardDto>("dashboard");

      Assert.Equal((ThisMonth.Year, ThisMonth.Month), (dashboard.Year, dashboard.Month));
      // Everything of the month, realised or not; transfers are not income nor expense.
      Assert.Equal(new MonthFiguresDto(4000m, 1640m, 0m, 140m), dashboard.Figures);
      // What is settled today, and where the month ends once everything open (overdue included) is settled.
      Assert.Equal((2500m, 2040m), (dashboard.Balance, dashboard.Forecast));
      Assert.Equal(
      [
         new AccountForecastDto(wallet.Id, wallet.Text, AccountType.General, 0m, -60m),
         new AccountForecastDto(checking.Id, checking.Text, AccountType.Bank, 1500m, 1100m),
         new AccountForecastDto(savings.Id, "Reserva", AccountType.Investment, 1000m, 1000m)
      ], dashboard.Accounts);
      Assert.Equal([late.Id], dashboard.Overdue.Select(x => x.Id));
      Assert.True(dashboard.Overdue[0].Overdue);
      // What is ahead does not stop at the end of the month: it is the next thirty days.
      var insuranceIsNear = nextMonth.DueDate <= Today.AddDays(30);
      long[] upcoming = insuranceIsNear ? [internet.Id, market.Id, nextMonth.Id] : [internet.Id, market.Id];
      Assert.Equal(upcoming, dashboard.Upcoming.Select(x => x.Id));
      Assert.Equal(checking.Text, dashboard.Upcoming[0].AccountText);

      // The balance day by day: what is overdue weighs today, the rest on the day it is due.
      Assert.Equal(31, dashboard.Ahead.Count);
      Assert.Equal((Today, Today.AddDays(30)), (dashboard.Ahead[0].Date, dashboard.Ahead[^1].Date));
      Assert.Equal(2500m - 320m - 80m - (endOfMonth == Today ? 60m : 0m), dashboard.Ahead[0].Balance);
      Assert.Equal(2040m, dashboard.Ahead.Single(x => x.Date == endOfMonth).Balance);
      Assert.Equal(2040m - (insuranceIsNear ? 999m : 0m), dashboard.Ahead[^1].Balance);
      Assert.Null(dashboard.Budget);

      Assert.Equal(12, dashboard.History.Count);
      Assert.Equal(new MonthTotalsDto(ThisMonth.Year, ThisMonth.Month, 4000m, 1640m, 2360m), dashboard.History[^1]);
      Assert.Equal(new MonthTotalsDto(twoMonthsAgo.Year, twoMonthsAgo.Month, 0m, 320m, -320m), dashboard.History[^3]);
      var first = ThisMonth.AddMonths(-11);
      Assert.Equal((first.Year, first.Month), (dashboard.History[0].Year, dashboard.History[0].Month));

      // A month that already ended: its own figures, today's balance; what is open is the same whatever the month.
      var past = await ana.Get<DashboardDto>($"dashboard?year={twoMonthsAgo.Year}&month={twoMonthsAgo.Month}");
      Assert.Equal(new MonthFiguresDto(0m, 320m, 0m, 320m), past.Figures);
      Assert.Equal((2500m, 2180m), (past.Balance, past.Forecast));
      Assert.Equal(upcoming, past.Upcoming.Select(x => x.Id));
      Assert.Equal([late.Id], past.Overdue.Select(x => x.Id));
      Assert.Equal((twoMonthsAgo.Year, twoMonthsAgo.Month, 320m), (past.History[^1].Year, past.History[^1].Month, past.History[^1].Expense));

      // A month ahead: where it ends once everything open until its last day is settled.
      var ahead = ThisMonth.AddMonths(1);
      var future = await ana.Get<DashboardDto>($"dashboard?year={ahead.Year}&month={ahead.Month}");
      Assert.Equal((2500m, 1041m, 999m), (future.Balance, future.Forecast, future.Figures.PendingExpense));

      // Paying what was late moves it out of the list and into the balance.
      await ana.Call(HttpMethod.Post, $"entries/{late.Id}/pay");
      var after = await ana.Get<DashboardDto>("dashboard");
      Assert.Empty(after.Overdue);
      Assert.Equal((2180m, 2040m), (after.Balance, after.Forecast));
   }
}
