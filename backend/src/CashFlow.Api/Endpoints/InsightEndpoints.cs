using CashFlow.Application.Abstractions;
using CashFlow.Application.Budgets;
using CashFlow.Application.Insights;
using CashFlow.Domain;
using Microsoft.AspNetCore.Mvc;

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

      reports.MapGet("/categories", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct, string? type = null, long? parentId = null) =>
            dispatcher.Send(new GetCategoryReportQuery(from, to, ApiV1.ParseEnum(type, EntryType.Expense, "type"), parentId), ct))
         .WithSummary("Where the money goes: totals by category, one level of the tree at a time")
         .WithDescription("`type` is `expense` (default) or `income`; `parentId` opens the subcategories of a category.");

      reports.MapGet("/budget", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetBudgetReportQuery(from, to), ct))
         .WithSummary("The ceilings against what was spent, month by month")
         .WithDescription("One line per budgeted expense category, with the months that went past its ceiling. Ceilings have no history: every month is measured against the current value.");

      reports.MapGet("/net-worth", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetNetWorthReportQuery(from, to), ct))
         .WithSummary("What the accounts held at the end of each month");

      reports.MapGet("/years", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetYearsReportQuery(from, to), ct))
         .WithSummary("Each year side by side: income, expense, result, inflation of the year and the amounts in today's money");

      reports.MapGet("/category-share", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct, string? type = null, long? categoryId = null) =>
            dispatcher.Send(new GetCategoryShareReportQuery(from, to, ApiV1.ParseEnum(type, EntryType.Expense, "type"), categoryId), ct))
         .WithSummary("How much of the income of each year every category took")
         .WithDescription("`type` is `expense` (default) or `income`; `categoryId` opens the subcategories of a category.");

      reports.MapGet("/compare", (
               [FromQuery(Name = "a.from")] DateOnly aFrom, [FromQuery(Name = "a.to")] DateOnly aTo,
               [FromQuery(Name = "b.from")] DateOnly bFrom, [FromQuery(Name = "b.to")] DateOnly bTo,
               IDispatcher dispatcher, CancellationToken ct, string? type = null, long? categoryId = null) =>
            dispatcher.Send(new ComparePeriodsQuery(aFrom, aTo, bFrom, bTo, ApiV1.ParseEnum<EntryType>(type, "type"), categoryId), ct))
         .WithSummary("Two periods compared category by category")
         .WithDescription("Periods are `a.from`/`a.to` and `b.from`/`b.to` (whole months). `type` limits to `expense` or `income`; `categoryId` opens a category.");

      reports.MapGet("/seasonality", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetSeasonalityReportQuery(from, to), ct))
         .WithSummary("What each month of the year usually looks like: median, average and range over the years of the period");

      reports.MapGet("/recurring", (IDispatcher dispatcher, CancellationToken ct, int months = 12, int minMonths = 9, DateOnly? to = null) =>
            dispatcher.Send(new GetRecurringReportQuery(months, minMonths, to), ct))
         .WithSummary("What shows up almost every month: the floor of the budget")
         .WithDescription("Looks at the `months` full months before `to` (today by default) and keeps the descriptions present in at least `minMonths` of them.");

      reports.MapGet("/inflation", (IDispatcher dispatcher, CancellationToken ct, int months = 12) =>
            dispatcher.Send(new GetInflationQuery(months), ct))
         .WithSummary("The price index of the workspace's currency accumulated over the last months")
         .WithDescription("What a bill would have to rise to keep up with prices: the index over the `months` up to the last one published.");

      reports.MapGet("/yield", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetYieldReportQuery(from, to), ct))
         .WithSummary("What the investment accounts paid each year, against the reference rate of the workspace's currency")
         .WithDescription("The reference rate is the usual yardstick of that currency (CDI for BRL, Treasury bills for USD); a currency without one gets the yield alone.");

      reports.MapGet("/commitments", (IDispatcher dispatcher, CancellationToken ct, int months = 12) =>
            dispatcher.Send(new GetCommitmentsQuery(months), ct))
         .WithSummary("What is already scheduled for the coming months: installments, fixed bills and one-off entries");
   }
}
