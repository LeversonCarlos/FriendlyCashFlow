using System.Text.Json;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;

namespace CashFlow.Api.Endpoints;

internal static class ApiV1
{
   /// <summary>Every route of the public API. Each file in this folder maps one resource.</summary>
   public static void MapApiV1(this WebApplication app)
   {
      var api = app.MapGroup("/api/v1");
      api.MapAuth();

      var secured = api.MapGroup(string.Empty).RequireAuthorization();
      secured.MapProfile();
      secured.MapWorkspaces();
      secured.MapApiTokens();
      secured.MapAccounts();
      secured.MapInvoices();
      secured.MapStatements();
      secured.MapAssistant();
      secured.MapCategories();
      secured.MapEntries();
      secured.MapTransfers();
      secured.MapRecurrences();
      secured.MapBudgets();
      secured.MapInsights();
      secured.MapImport();
   }

   /// <summary>
   /// Reads an enum from the query string the way the JSON bodies spell it (<c>expense</c>, <c>future</c>), whatever the casing.
   /// </summary>
   public static T ParseEnum<T>(string? value, T fallback, string parameter) where T : struct, Enum
   {
      if (string.IsNullOrWhiteSpace(value)) return fallback;
      if (Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)) return parsed;
      throw Errors.Validation(parameter, "Valor inválido. Use um destes: {0}.", string.Join(", ", Enum.GetNames<T>().Select(JsonNamingPolicy.CamelCase.ConvertName)));
   }

   public static T? ParseEnum<T>(string? value, string parameter) where T : struct, Enum =>
      string.IsNullOrWhiteSpace(value) ? null : ParseEnum(value, default(T), parameter);

   /// <summary>Sends a command that returns nothing and answers 204.</summary>
   public static async Task<IResult> NoContent(this IDispatcher dispatcher, IRequest<Unit> command, CancellationToken ct)
   {
      await dispatcher.Send(command, ct);
      return Results.NoContent();
   }
}
