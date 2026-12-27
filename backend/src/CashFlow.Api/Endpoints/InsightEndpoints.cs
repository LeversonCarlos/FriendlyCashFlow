using CashFlow.Application.Abstractions;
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
         .WithSummary("Indicators, balances, bills, top expenses and insights of a month")
         .WithDescription("The best single call to understand the financial situation. Defaults to the current month.");

      var reports = api.MapGroup("/reports").WithTags("Insights");

      reports.MapGet("/cashflow", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetCashflowReportQuery(from, to), ct))
         .WithSummary("Income, expense and result month by month");

      reports.MapGet("/categories", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct, string? type = null, long? parentId = null) =>
            dispatcher.Send(new GetCategoryReportQuery(from, to, ApiV1.ParseEnum(type, EntryType.Expense, "type"), parentId), ct))
         .WithSummary("Where the money goes: totals by category, one level of the tree at a time")
         .WithDescription("`type` is `expense` (default) or `income`; `parentId` opens the subcategories of a category.");

      reports.MapGet("/net-worth", (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetNetWorthReportQuery(from, to), ct))
         .WithSummary("What the accounts held at the end of each month");

      reports.MapGet("/commitments", (IDispatcher dispatcher, CancellationToken ct, int months = 12) =>
            dispatcher.Send(new GetCommitmentsQuery(months), ct))
         .WithSummary("What is already scheduled for the coming months: installments, fixed bills and one-off entries");
   }
}
