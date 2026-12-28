using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CashFlow.Application.Insights;
using CashFlow.Domain.Insights;

namespace CashFlow.Infrastructure.Insights;

/// <summary>
/// The indices of the Brazilian real, read from the Banco Central do Brasil (SGS), a public API that needs
/// no key. The request is only the number of the series: nothing about who is asking leaves the server.
/// </summary>
internal sealed class BrazilIndexSource(HttpClient http) : IEconomicIndexSource
{
   public const string BaseAddress = "https://api.bcb.gov.br/";

   /// <summary>Consumer price index (IBGE), the official inflation. Series 433: variation in the month, in percent.</summary>
   private static readonly EconomicIndex Ipca = new("IPCA", "IBGE");

   /// <summary>Interbank deposit rate, the usual yardstick for fixed income. Series 4391: accumulated in the month, in percent.</summary>
   private static readonly EconomicIndex Cdi = new("CDI", "Banco Central do Brasil");

   public string Currency => "BRL";

   public EconomicIndex? Of(IndexKind kind) => kind switch
   {
      IndexKind.Prices => Ipca,
      IndexKind.Reference => Cdi,
      _ => null
   };

   public async Task<IReadOnlyList<IndexReading>> FetchAsync(IndexKind kind, CancellationToken ct)
   {
      var series = kind switch
      {
         IndexKind.Prices => 433,
         IndexKind.Reference => 4391,
         _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown index.")
      };

      using var response = await http.GetAsync($"dados/serie/bcdata.sgs.{series}/dados?formato=json", ct);
      response.EnsureSuccessStatusCode();

      var points = await response.Content.ReadFromJsonAsync<List<Point>>(ct) ?? [];
      var readings = new List<IndexReading>(points.Count);
      foreach (var point in points)
      {
         if (!DateOnly.TryParseExact(point.Date, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
         if (!decimal.TryParse(point.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate)) continue;
         readings.Add(new IndexReading(date.Year, date.Month, rate));
      }
      if (readings.Count == 0) throw new InvalidDataException("The index source answered without any reading.");
      return readings;
   }

   private sealed record Point([property: JsonPropertyName("data")] string? Date, [property: JsonPropertyName("valor")] string? Value);
}
