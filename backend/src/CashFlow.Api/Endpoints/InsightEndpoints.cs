using CashFlow.Application.Abstractions;
using CashFlow.Application.Budgets;
using CashFlow.Application.Insights;
using CashFlow.Domain;

namespace CashFlow.Api.Endpoints;

internal static class InsightEndpoints
{
   public static void MapInsights(this RouteGroupBuilder api)
   {
      api.MapGet("/dashboard", (IDispatcher dispatcher, CancellationToken ct, int? year = null, int? month = null) =>
            dispatcher.Send(new GetDashboardQuery(year, month), ct))
         .WithTags("Insights")
         .WithSummary("Balances and end-of-month forecast per account, what is overdue or about to be due, and the last twelve months")
         .WithDescription("What the home screen shows. Defaults to the current month.");

      api.MapGet("/insights/month", (IDispatcher dispatcher, CancellationToken ct, int? year = null, int? month = null) =>
            dispatcher.Send(new GetMonthInsightsQuery(year, month), ct))
         .WithTags("Insights")
         .WithSummary("Indicators, bills, top expenses, budget and insights of a month")
         .WithDescription("The best single call to understand the financial situation of a month. Defaults to the current month.");

      var reports = api.MapGroup("/reports").WithTags("Insights");

      reports.MapGet("/cashflow", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetCashflowReportQuery(from, to), ct))
         .WithSummary("Income, expense and result month by month");

      reports.MapGet("/categories", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct, string? type = null, long? parentId = null, string? by = null) =>
            dispatcher.Send(new GetCategoryReportQuery(
               from, to, ApiV1.ParseEnum(type, EntryType.Expense, "type"), parentId, ApiV1.ParseEnum(by, CategoryReportLine.Category, "by")), ct))
         .WithSummary("Where the money goes and what changed: totals by category or by description, against the period right before")
         .WithDescription("`type` is `expense` (default) or `income`; `parentId` looks inside a category. `by` is `category` (default: one level of the tree at a time) or `description`: the 50 largest, and the rest added up in the last item.");

      reports.MapGet("/budget", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetBudgetReportQuery(from, to), ct))
         .WithSummary("The ceilings against what was spent, month by month")
         .WithDescription("One line per budgeted expense category, with the months that went past its ceiling. Ceilings have no history: every month is measured against the current value.");

      reports.MapGet("/net-worth", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetNetWorthReportQuery(from, to), ct))
         .WithSummary("What the accounts held at the end of each month, and each account before and after the period");

      reports.MapGet("/yield", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetYieldReportQuery(from, to), ct))
         .WithSummary("What the investment accounts paid each year, in money and over the balance they held");

      reports.MapGet("/commitments", (IDispatcher dispatcher, CancellationToken ct, int months = 12, DateOnly? from = null, DateOnly? to = null) =>
            dispatcher.Send(new GetCommitmentsQuery(months, from, to), ct))
         .WithSummary("What is already scheduled for the coming months: installments, fixed bills and one-off entries")
         .WithDescription("`months` counts from the current month. `from` and `to` together choose the months instead, whole ones, up to ten years.");
   }
}
