using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CashFlow.Application.Insights;
using CashFlow.Domain.Insights;

namespace CashFlow.Infrastructure.Insights;

/// <summary>
/// Reads the monthly series of the Banco Central do Brasil (SGS), a public API that needs no key.
/// The request is only the number of the series: nothing about who is asking leaves the server.
/// </summary>
internal sealed class BancoCentralIndexSource(HttpClient http) : IIndexRateSource
{
   public const string BaseAddress = "https://api.bcb.gov.br/";
   public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

   /// <summary>Several times the whole history of a monthly series; an answer beyond this is not what was asked for and is refused.</summary>
   public const int MaxResponseBytes = 512 * 1024;

   /// <summary>IPCA: monthly variation (433). CDI: accumulated in the month (4391). Both in percent.</summary>
   private static readonly Dictionary<string, int> Series = new() { [IndexRate.Ipca] = 433, [IndexRate.Cdi] = 4391 };

   public async Task<IReadOnlyList<IndexReading>> FetchAsync(string indexCode, CancellationToken ct)
   {
      if (!Series.TryGetValue(indexCode, out var series)) throw new ArgumentOutOfRangeException(nameof(indexCode), indexCode, "Unknown index.");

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
