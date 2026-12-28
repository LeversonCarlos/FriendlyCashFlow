using CashFlow.Application.Abstractions;
using CashFlow.Application.Budgets;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Insights;

/// <summary>Indicators, bills, top expenses, budget and insights of a month, for analysis. Defaults to the current month.</summary>
public sealed record GetMonthInsightsQuery(int? Year = null, int? Month = null) : IQuery<MonthInsightsDto>;

public sealed record MonthInsightsDto(
   int Year, int Month,
   MonthKpisDto Kpis,
   IReadOnlyList<AccountBalanceDto> Accounts,
   BillsDto Bills,
   IReadOnlyList<CategoryShareDto> TopExpenses,
   IReadOnlyList<MonthTotalsDto> Cashflow,
   BudgetSummaryDto? Budget,
   IReadOnlyList<InsightDto> Insights);

/// <param name="Expense">Expenses of the month, as a positive amount.</param>
/// <param name="SavingsRate">Share of the income that was not spent; null without income.</param>
/// <param name="AverageIncome">Monthly average of the twelve previous months.</param>
/// <param name="Balance">Money available now on the active accounts (settled entries only).</param>
/// <param name="ProjectedBalance">Balance at the end of the month if everything pending is settled.</param>
public sealed record MonthKpisDto(
   decimal Income, decimal Expense, decimal Net, decimal? SavingsRate,
   decimal PendingIncome, decimal PendingExpense,
   decimal PreviousIncome, decimal PreviousExpense,
   decimal AverageIncome, decimal AverageExpense,
   decimal Balance, decimal ProjectedBalance);

public sealed record AccountBalanceDto(long Id, string Text, AccountType Type, decimal Balance, decimal Pending);

/// <param name="Items">Overdue entries and the ones due in the next days, oldest first.</param>
public sealed record BillsDto(int OverdueCount, decimal OverdueTotal, decimal UpcomingExpense, decimal UpcomingIncome, IReadOnlyList<EntryDto> Items);

/// <param name="Share">Part of the month's expenses, from 0 to 1.</param>
/// <param name="Average">Monthly average of the six previous months.</param>
public sealed record CategoryShareDto(long? CategoryId, string Text, decimal Total, decimal Share, decimal Average);

public sealed record MonthTotalsDto(int Year, int Month, decimal Income, decimal Expense, decimal Net);

public sealed record BudgetSummaryDto(decimal Budget, decimal Spent, decimal Ratio, int OverBudget);

/// <param name="Kind">Stable identifier of the kind of insight, e.g. <c>overdue</c>.</param>
/// <param name="Severity"><c>positive</c>, <c>info</c>, <c>warning</c> or <c>critical</c>.</param>
public sealed record InsightDto(string Kind, string Severity, string Title, string Message);

internal sealed class GetMonthInsightsHandler(
   IAppDbContext db, LedgerStatistics statistics, BudgetCalculator budgets, EntryMapper mapper, Lookups lookups, DateConvention dates)
   : IRequestHandler<GetMonthInsightsQuery, MonthInsightsDto>
{
   private const int HistoryMonths = 12;
   private const int UpcomingDays = 15;

   public async Task<MonthInsightsDto> Handle(GetMonthInsightsQuery request, CancellationToken ct)
   {
      var today = dates.Today;
      var (start, end) = DateConvention.Month(request.Year ?? today.Year, request.Month ?? today.Month);
      var totals = await statistics.ByMonthAndCategoryAsync(start.AddMonths(-HistoryMonths), end, ct);

      var cashflow = DateConvention.EachMonth(start.AddMonths(-HistoryMonths + 1), end).Select(month => MonthTotals(totals, month)).ToList();
      var history = DateConvention.EachMonth(start.AddMonths(-HistoryMonths), start).Select(month => MonthTotals(totals, month)).ToList();
      var current = cashflow[^1];
      var previous = MonthTotals(totals, start.AddMonths(-1));
      var ofMonth = totals.Where(x => x.Month == start).ToList();

      var accounts = await AccountsAsync(end, ct);
      var kpis = new MonthKpisDto(
         current.Income, current.Expense, current.Net,
         current.Income > 0 ? Math.Round(current.Net / current.Income, 4) : null,
         ofMonth.Where(x => x.Type == EntryType.Income).Sum(x => x.Pending),
         ofMonth.Where(x => x.Type == EntryType.Expense).Sum(x => x.Pending),
         previous.Income, previous.Expense,
         Math.Round(history.Average(x => x.Income), 2), Math.Round(history.Average(x => x.Expense), 2),
         accounts.Balance, accounts.Projected);

      var bills = await BillsAsync(today, ct);
      var topExpenses = TopExpenses(totals, start, new CategoryRollup(await lookups.CategoriesAsync(ct)));
      var budget = await budgets.ComputeAsync(start.Year, start.Month, ct);
      var budgetSummary = budget.Budget > 0
         ? new BudgetSummaryDto(budget.Budget, budget.Spent, budget.Ratio, budget.Lines.Count(x => x.Type == EntryType.Expense && x.Budget > 0 && x.Spent > x.Budget))
         : null;
      var uncategorized = await db.Entries.WithoutTransfers().Between(start, end).CountAsync(x => x.CategoryID == null, ct);

      var insights = InsightAdvisor.Advise(kpis, bills, topExpenses, budgetSummary, uncategorized);
      return new MonthInsightsDto(start.Year, start.Month, kpis, accounts.Items, bills, topExpenses, cashflow, budgetSummary, insights);
   }

   internal static MonthTotalsDto MonthTotals(IEnumerable<MonthCategoryTotal> totals, DateTime month)
   {
      decimal income = 0, expense = 0;
      foreach (var total in totals)
      {
         if (total.Month != month) continue;
         if (total.Type == EntryType.Income) income += total.Total;
         else expense += total.Total;
      }
      return new MonthTotalsDto(month.Year, month.Month, income, expense, income - expense);
   }

   private async Task<(IReadOnlyList<AccountBalanceDto> Items, decimal Balance, decimal Projected)> AccountsAsync(DateTime endOfMonth, CancellationToken ct)
   {
      var active = await db.Accounts.AsNoTracking().Where(x => x.Active).OrderBy(x => x.Type).ThenBy(x => x.Text).ToListAsync(ct);
      var now = await statistics.PositionsAsync(ct: ct);
      var atMonthEnd = await statistics.PositionsAsync(endOfMonth, ct);

      var items = active.Select(account =>
      {
         var position = now.GetValueOrDefault(account.AccountID);
         return new AccountBalanceDto(account.AccountID, account.Text, account.Kind, position.Paid, position.Total - position.Paid);
      }).ToList();
      return (items, items.Sum(x => x.Balance), active.Sum(x => atMonthEnd.GetValueOrDefault(x.AccountID).Total));
   }

   private async Task<BillsDto> BillsAsync(DateOnly today, CancellationToken ct)
   {
      var from = today.ToDateTime(TimeOnly.MinValue);
      var until = from.AddDays(UpcomingDays + 1);
      var pending = await db.Entries.AsNoTracking()
         .Where(x => !x.Paid && x.DueDate < until)
         .OrderBy(x => x.DueDate).ThenBy(x => x.EntryID)
         .Take(500)
         .ToListAsync(ct);

      var overdue = pending.Where(x => x.DueDate < from).ToList();
      var upcoming = pending.Where(x => x.DueDate >= from).ToList();
      return new BillsDto(
         overdue.Count,
         -overdue.Sum(x => x.SignedValue),
         upcoming.Where(x => x.Kind == EntryType.Expense).Sum(x => x.EntryValue),
         upcoming.Where(x => x.Kind == EntryType.Income).Sum(x => x.EntryValue),
         await mapper.MapAsync(pending.Take(12), ct));
   }

   private static List<CategoryShareDto> TopExpenses(List<MonthCategoryTotal> totals, DateTime month, CategoryRollup rollup)
   {
      var expenses = totals.Where(x => x.Type == EntryType.Expense).ToList();
      var monthTotal = expenses.Where(x => x.Month == month).Sum(x => x.Total);
      var sixMonthsAgo = month.AddMonths(-6);
      var average = expenses.Where(x => x.Month >= sixMonthsAgo && x.Month < month)
         .GroupBy(x => rollup.RootOf(x.CategoryId) ?? 0)
         .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Total) / 6, 2));

      return [.. expenses.Where(x => x.Month == month)
         .GroupBy(x => rollup.RootOf(x.CategoryId))
         .Select(g => new CategoryShareDto(
            g.Key, rollup.NameOf(g.Key, Loc.T("Sem categoria")), g.Sum(x => x.Total),
            monthTotal > 0 ? Math.Round(g.Sum(x => x.Total) / monthTotal, 4) : 0,
            average.GetValueOrDefault(g.Key ?? 0)))
         .OrderByDescending(x => x.Total)
         .Take(8)];
   }
}

/// <summary>Turns the numbers of the month into a few sentences worth the reader's attention.</summary>
internal static class InsightAdvisor
{
   private const decimal SpikeRatio = 1.3m;
   private const decimal SpikeMinimum = 100m;

   public static IReadOnlyList<InsightDto> Advise(
      MonthKpisDto kpis, BillsDto bills, IReadOnlyList<CategoryShareDto> topExpenses, BudgetSummaryDto? budget, int uncategorized)
   {
      var insights = new List<InsightDto>();

      if (bills.OverdueCount > 0)
         insights.Add(new("overdue", "critical", Loc.T("Contas em atraso"),
            Loc.T("Há {0} lançamentos vencidos em aberto, somando {1}.", bills.OverdueCount, Loc.Money(Math.Abs(bills.OverdueTotal)))));

      if (kpis.ProjectedBalance < 0)
         insights.Add(new("negative-projection", "critical", Loc.T("Saldo previsto negativo"),
            Loc.T("Se tudo o que está pendente for pago, o mês fecha em {0}.", Loc.Money(kpis.ProjectedBalance))));

      if (kpis.Income > 0 && kpis.Net < 0)
         insights.Add(new("deficit", "warning", Loc.T("Despesas acima das receitas"),
            Loc.T("Neste mês as despesas superam as receitas em {0}.", Loc.Money(-kpis.Net))));
      else if (kpis.SavingsRate >= 0.2m)
         insights.Add(new("savings", "positive", Loc.T("Boa taxa de poupança"),
            Loc.T("Você está guardando {0} da renda deste mês.", Loc.Percent(kpis.SavingsRate.Value))));

      if (budget is { OverBudget: > 0 })
         insights.Add(new("over-budget", "warning", Loc.T("Orçamento estourado"),
            Loc.T("{0} categorias já passaram do orçamento do mês.", budget.OverBudget)));

      foreach (var spike in topExpenses.Where(x => x.Average > 0 && x.Total >= x.Average * SpikeRatio && x.Total - x.Average >= SpikeMinimum).Take(2))
         insights.Add(new("spike", "warning", Loc.T("Gasto acima do habitual"),
            Loc.T("{0}: {1} neste mês, {2} acima da média dos últimos 6 meses.",
               spike.Text, Loc.Money(spike.Total), Loc.Percent(spike.Total / spike.Average - 1))));

      if (uncategorized > 0)
         insights.Add(new("uncategorized", "info", Loc.T("Lançamentos sem categoria"),
            Loc.T("{0} lançamentos do mês estão sem categoria; classifique-os para relatórios mais fiéis.", uncategorized)));

      return insights;
   }
}
