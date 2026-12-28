using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CashFlow.Application.Insights;
using CashFlow.Domain.Insights;

namespace CashFlow.Infrastructure.Insights;

/// <summary>
/// The indices of the United States dollar, read from two public APIs of its government that need no key:
/// the Bureau of Labor Statistics for consumer prices and the Treasury for what its bills pay.
/// The requests name a series and a period: nothing about who is asking leaves the server.
/// </summary>
internal sealed class UnitedStatesIndexSource(HttpClient http, TimeProvider clock) : IEconomicIndexSource
{
   public const string PricesAddress = "https://api.bls.gov/publicAPI/v1/timeseries/data/";

   /// <summary>CPI-U, all items, U.S. city average, not seasonally adjusted: the inflation people quote.</summary>
   private const string PricesSeriesId = "CUUR0000SA0";

   /// <summary>Average interest rate of the Treasury bills outstanding at the end of each month, in percent a year.</summary>
   public const string BillsAddress =
      "https://api.fiscaldata.treasury.gov/services/api/fiscal_service/v2/accounting/od/avg_interest_rates" +
      "?filter=security_desc:eq:Treasury%20Bills&fields=record_date,avg_interest_rate_amt&sort=record_date&page%5Bsize%5D=1000";

   /// <summary>
   /// The keyless API answers ten years at a time and a few requests a day; three decades are three requests.
   /// The years go in the body: asked in the address, it answers the last three whatever the years.
   /// </summary>
   private const int YearsPerRequest = 10;
   private const int YearsOfHistory = 30;

   private static readonly EconomicIndex ConsumerPrices = new("CPI-U", "U.S. Bureau of Labor Statistics");
   private static readonly EconomicIndex TreasuryBills = new("T-Bills", "U.S. Department of the Treasury");

   public string Currency => "USD";

   public EconomicIndex? Of(IndexKind kind) => kind switch
   {
      IndexKind.Prices => ConsumerPrices,
      IndexKind.Reference => TreasuryBills,
      _ => null
   };

   public async Task<IReadOnlyList<IndexReading>> FetchAsync(IndexKind kind, CancellationToken ct)
   {
      var readings = kind switch
      {
         IndexKind.Prices => await PricesAsync(ct),
         IndexKind.Reference => await BillsAsync(ct),
         _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown index.")
      };
      if (readings.Count == 0) throw new InvalidDataException("The index source answered without any reading.");
      return readings;
   }

   /// <summary>The source publishes the level of the index; what the reports use is how much it moved in each month.</summary>
   private async Task<List<IndexReading>> PricesAsync(CancellationToken ct)
   {
      var levels = new SortedDictionary<(int Year, int Month), decimal>();
      var last = clock.GetUtcNow().Year;
      for (var from = last - YearsOfHistory + 1; from <= last; from += YearsPerRequest)
      {
         var question = new PricesQuestion(
            [PricesSeriesId], from.ToString(CultureInfo.InvariantCulture), Math.Min(from + YearsPerRequest - 1, last).ToString(CultureInfo.InvariantCulture));
         using var response = await http.PostAsJsonAsync(PricesAddress, question, ct);
         response.EnsureSuccessStatusCode();
         var answer = await response.Content.ReadFromJsonAsync<PricesAnswer>(ct);
         if (answer?.Status != "REQUEST_SUCCEEDED") throw new InvalidDataException("The price index source refused the request.");
         foreach (var point in answer.Results?.Series?.SelectMany(x => x.Data ?? []) ?? [])
         {
            // M01 to M12 are the months; M13 is the average of the year. A month that was not measured comes as "-".
            if (point.Period is not ['M', _, _] || !int.TryParse(point.Period.AsSpan(1), out var month) || month is < 1 or > 12) continue;
            if (!int.TryParse(point.Year, out var year)) continue;
            if (!decimal.TryParse(point.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var level) || level <= 0) continue;
            levels[(year, month)] = level;
         }
      }
      return Variations(levels);
   }

   /// <summary>
   /// From levels to monthly variations. A month the source skipped is recorded as no change, and the month
   /// that follows carries all that moved since the last one measured: the accumulated result stays right.
   /// </summary>
   internal static List<IndexReading> Variations(SortedDictionary<(int Year, int Month), decimal> levels)
   {
      var readings = new List<IndexReading>();
      ((int Year, int Month) Month, decimal Level)? previous = null;
      foreach (var (month, level) in levels)
      {
         if (previous is { } before)
         {
            for (var skipped = Next(before.Month); skipped != month; skipped = Next(skipped)) readings.Add(new IndexReading(skipped.Year, skipped.Month, 0m));
            readings.Add(new IndexReading(month.Year, month.Month, Math.Round((level / before.Level - 1) * 100, 4)));
         }
         previous = (month, level);
      }
      return readings;
   }

   private static (int Year, int Month) Next((int Year, int Month) month) => month.Month == 12 ? (month.Year + 1, 1) : (month.Year, month.Month + 1);

   /// <summary>A rate a year becomes what it pays in one month: a twelfth of it, close enough for a yardstick.</summary>
   private async Task<List<IndexReading>> BillsAsync(CancellationToken ct)
   {
      var answer = await http.GetFromJsonAsync<BillsAnswer>(BillsAddress, ct);
      var readings = new List<IndexReading>();
      foreach (var point in answer?.Data ?? [])
      {
         if (!DateOnly.TryParseExact(point.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
         if (!decimal.TryParse(point.Rate, NumberStyles.Float, CultureInfo.InvariantCulture, out var yearly)) continue;
         readings.Add(new IndexReading(date.Year, date.Month, Math.Round(yearly / 12, 4)));
      }
      return readings;
   }

   private sealed record PricesQuestion(
      [property: JsonPropertyName("seriesid")] string[] Series, [property: JsonPropertyName("startyear")] string From,
      [property: JsonPropertyName("endyear")] string To);

   private sealed record PricesAnswer(
      [property: JsonPropertyName("status")] string? Status, [property: JsonPropertyName("Results")] PricesResults? Results);

   private sealed record PricesResults([property: JsonPropertyName("series")] List<PricesSeries>? Series);

   private sealed record PricesSeries([property: JsonPropertyName("data")] List<PricesPoint>? Data);

   private sealed record PricesPoint(
      [property: JsonPropertyName("year")] string? Year, [property: JsonPropertyName("period")] string? Period,
      [property: JsonPropertyName("value")] string? Value);

   private sealed record BillsAnswer([property: JsonPropertyName("data")] List<BillsPoint>? Data);

   private sealed record BillsPoint(
      [property: JsonPropertyName("record_date")] string? Date, [property: JsonPropertyName("avg_interest_rate_amt")] string? Rate);
}
