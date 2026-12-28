using System.Net;
using System.Text;
using CashFlow.Application.Insights;
using CashFlow.Domain.Insights;
using CashFlow.Infrastructure.Insights;

namespace CashFlow.UnitTests.Infrastructure;

public class IndexSeriesTests
{
   private static readonly IndexSeries Series = new(
   [
      new IndexReading(2025, 10, 1m), new IndexReading(2025, 11, 2m), new IndexReading(2025, 12, 0.5m)
   ]);

   private static DateTime Month(int year, int month) => new(year, month, 1);

   [Fact]
   public void The_reference_is_the_last_month_published() => Assert.Equal((2025, 12), (Series.ReferenceYear, Series.ReferenceMonth));

   [Fact]
   public void Rates_compound_over_the_months_asked_for()
   {
      Assert.Equal(0.0302m, Series.Accumulated([Month(2025, 10), Month(2025, 11)]));
      Assert.Equal(0.0354m, Series.Accumulated([Month(2025, 10), Month(2025, 11), Month(2025, 12)]));
      // Months that were not published yet do not count; with none published there is nothing to say.
      Assert.Equal(0.005m, Series.Accumulated([Month(2025, 12), Month(2026, 1)]));
      Assert.Null(Series.Accumulated([Month(2026, 1), Month(2026, 2)]));
   }

   [Fact]
   public void An_amount_is_corrected_by_the_months_after_it_until_the_reference()
   {
      Assert.Equal(100m, Series.ToReference(Month(2025, 12), 100m));
      Assert.Equal(100.5m, Math.Round(Series.ToReference(Month(2025, 11), 100m), 4));
      Assert.Equal(102.51m, Math.Round(Series.ToReference(Month(2025, 10), 100m), 4));
      // Before the series began: corrected by all of it. After the reference: left as it is.
      Assert.Equal(103.5351m, Math.Round(Series.ToReference(Month(2019, 1), 100m), 4));
      Assert.Equal(100m, Series.ToReference(Month(2026, 3), 100m));
   }
}

/// <summary>Answers every request with the same status and the body chosen for what was sent, and remembers what was asked.</summary>
internal sealed class CannedAnswers(HttpStatusCode status, Func<string, string> body) : HttpMessageHandler
{
   public CannedAnswers(HttpStatusCode status, string body) : this(status, _ => body) { }

   public List<HttpRequestMessage> Requests { get; } = [];

   /// <summary>The body of each request, in order; empty for a request without one.</summary>
   public List<string> Sent { get; } = [];

   protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
   {
      Requests.Add(request);
      Sent.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
      return new HttpResponseMessage(status) { Content = new StringContent(body(Sent[^1]), Encoding.UTF8, "application/json") };
   }
}

public class BrazilIndexSourceTests
{
   private static (BrazilIndexSource Source, CannedAnswers Handler) Source(HttpStatusCode status, string body)
   {
      var handler = new CannedAnswers(status, body);
      return (new BrazilIndexSource(new HttpClient(handler) { BaseAddress = new Uri(BrazilIndexSource.BaseAddress) }), handler);
   }

   [Fact]
   public void It_speaks_of_the_real_and_names_its_two_indices()
   {
      var source = Source(HttpStatusCode.OK, "[]").Source;

      Assert.Equal(("BRL", "IPCA", "CDI"), (source.Currency, source.Of(IndexKind.Prices)?.Code, source.Of(IndexKind.Reference)?.Code));
   }

   [Fact]
   public async Task The_series_is_read_in_the_format_the_bank_publishes_it()
   {
      var (source, handler) = Source(HttpStatusCode.OK,
         """[{"data":"01/01/1995","valor":"1.70"},{"data":"01/02/1995","valor":"1.02"},{"data":"sem data","valor":"9"},{"data":"01/03/1995","valor":"-0.21"}]""");

      var readings = await source.FetchAsync(IndexKind.Prices, CancellationToken.None);

      Assert.Equal([new IndexReading(1995, 1, 1.70m), new IndexReading(1995, 2, 1.02m), new IndexReading(1995, 3, -0.21m)], readings);
      // The request says which series and nothing else: no credentials, no cookies, nothing about a user.
      var request = Assert.Single(handler.Requests);
      Assert.Equal("https://api.bcb.gov.br/dados/serie/bcdata.sgs.433/dados?formato=json", request.RequestUri!.ToString());
      Assert.Null(request.Headers.Authorization);
      Assert.False(request.Headers.Contains("Cookie"));
      Assert.Null(request.Content);
   }

   [Fact]
   public async Task The_reference_rate_is_another_series()
   {
      var (source, handler) = Source(HttpStatusCode.OK, """[{"data":"01/12/2025","valor":"1.16"}]""");

      Assert.Equal([new IndexReading(2025, 12, 1.16m)], await source.FetchAsync(IndexKind.Reference, CancellationToken.None));
      Assert.EndsWith("bcdata.sgs.4391/dados?formato=json", handler.Requests[0].RequestUri!.ToString());
   }

   [Fact]
   public async Task An_answer_that_is_not_the_series_is_a_failure_not_an_empty_index()
   {
      await Assert.ThrowsAsync<HttpRequestException>(() => Source(HttpStatusCode.BadGateway, "").Source.FetchAsync(IndexKind.Prices, CancellationToken.None));
      await Assert.ThrowsAsync<InvalidDataException>(() => Source(HttpStatusCode.OK, "[]").Source.FetchAsync(IndexKind.Prices, CancellationToken.None));
      await Assert.ThrowsAnyAsync<Exception>(() => Source(HttpStatusCode.OK, "<html>manutenção</html>").Source.FetchAsync(IndexKind.Prices, CancellationToken.None));
      await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Source(HttpStatusCode.OK, "[]").Source.FetchAsync((IndexKind)99, CancellationToken.None));
   }
}

public class UnitedStatesIndexSourceTests
{
   private sealed class Clock(int year) : TimeProvider
   {
      public override DateTimeOffset GetUtcNow() => new(year, 6, 15, 12, 0, 0, TimeSpan.Zero);
   }

   private static (UnitedStatesIndexSource Source, CannedAnswers Handler) Source(HttpStatusCode status, Func<string, string> body)
   {
      var handler = new CannedAnswers(status, body);
      return (new UnitedStatesIndexSource(new HttpClient(handler), new Clock(2026)), handler);
   }

   private static string Prices(params (string Year, string Period, string Value)[] points) =>
      """{"status":"REQUEST_SUCCEEDED","message":[],"Results":{"series":[{"seriesID":"CUUR0000SA0","data":[""" +
      string.Join(',', points.Select(x => $$"""{"year":"{{x.Year}}","period":"{{x.Period}}","periodName":"x","value":"{{x.Value}}","footnotes":[{}]}""")) +
      "]}]}}";

   [Fact]
   public void It_speaks_of_the_dollar_and_names_its_two_indices()
   {
      var source = Source(HttpStatusCode.OK, _ => "{}").Source;

      Assert.Equal(("USD", "CPI-U", "T-Bills"), (source.Currency, source.Of(IndexKind.Prices)?.Code, source.Of(IndexKind.Reference)?.Code));
   }

   [Fact]
   public async Task Price_levels_become_the_variation_of_each_month()
   {
      // The newest comes first, as the bureau sends it; M13 is the average of the year and "-" a month that was not measured.
      var (source, handler) = Source(HttpStatusCode.OK, sent => sent.Contains("\"startyear\":\"2017\"")
         ? Prices(("2026", "M13", "330.000"), ("2026", "M03", "306.000"), ("2026", "M02", "303.000"), ("2026", "M01", "300.000"),
            ("2025", "M12", "297.000"), ("2025", "M11", "-"), ("2025", "M10", "294.000"))
         : Prices());

      var readings = await source.FetchAsync(IndexKind.Prices, CancellationToken.None);

      Assert.Equal(
      [
         // November was not measured: it stands still and December carries what moved since October.
         new IndexReading(2025, 11, 0m), new IndexReading(2025, 12, 1.0204m),
         new IndexReading(2026, 1, 1.0101m), new IndexReading(2026, 2, 1m), new IndexReading(2026, 3, 0.9901m)
      ], readings);

      // Thirty years in three requests of ten, each one naming the series and the years and nothing else.
      Assert.Equal(
      [
         """{"seriesid":["CUUR0000SA0"],"startyear":"1997","endyear":"2006"}""",
         """{"seriesid":["CUUR0000SA0"],"startyear":"2007","endyear":"2016"}""",
         """{"seriesid":["CUUR0000SA0"],"startyear":"2017","endyear":"2026"}"""
      ], handler.Sent);
      Assert.All(handler.Requests, request =>
      {
         Assert.Equal((HttpMethod.Post, "https://api.bls.gov/publicAPI/v1/timeseries/data/"), (request.Method, request.RequestUri!.ToString()));
         Assert.Null(request.Headers.Authorization);
         Assert.False(request.Headers.Contains("Cookie"));
      });
   }

   [Fact]
   public async Task What_treasury_bills_pay_a_year_becomes_what_they_pay_in_a_month()
   {
      var (source, handler) = Source(HttpStatusCode.OK, _ =>
         """{"data":[{"record_date":"2026-10-31","avg_interest_rate_amt":"4.014"},{"record_date":"sem data","avg_interest_rate_amt":"9"},{"record_date":"2026-11-30","avg_interest_rate_amt":"4.101"}],"meta":{"count":3}}""");

      var readings = await source.FetchAsync(IndexKind.Reference, CancellationToken.None);

      Assert.Equal([new IndexReading(2026, 10, 0.3345m), new IndexReading(2026, 11, 0.3418m)], readings);
      var request = Assert.Single(handler.Requests);
      Assert.StartsWith("https://api.fiscaldata.treasury.gov/services/api/fiscal_service/v2/accounting/od/avg_interest_rates?", request.RequestUri!.ToString());
      Assert.Equal((HttpMethod.Get, (HttpContent?)null), (request.Method, request.Content));
      Assert.Null(request.Headers.Authorization);
   }

   [Fact]
   public async Task An_answer_that_is_not_the_series_is_a_failure_not_an_empty_index()
   {
      // The keyless API of the bureau refuses after a few requests in a day, with a status of its own.
      await Assert.ThrowsAsync<InvalidDataException>(() =>
         Source(HttpStatusCode.OK, _ => """{"status":"REQUEST_NOT_PROCESSED","message":["daily threshold"],"Results":{}}""").Source.FetchAsync(IndexKind.Prices, CancellationToken.None));
      await Assert.ThrowsAsync<InvalidDataException>(() => Source(HttpStatusCode.OK, _ => Prices()).Source.FetchAsync(IndexKind.Prices, CancellationToken.None));
      await Assert.ThrowsAsync<HttpRequestException>(() => Source(HttpStatusCode.BadGateway, _ => "").Source.FetchAsync(IndexKind.Reference, CancellationToken.None));
      await Assert.ThrowsAsync<InvalidDataException>(() => Source(HttpStatusCode.OK, _ => """{"data":[]}""").Source.FetchAsync(IndexKind.Reference, CancellationToken.None));
      await Assert.ThrowsAnyAsync<Exception>(() => Source(HttpStatusCode.OK, _ => "<html>maintenance</html>").Source.FetchAsync(IndexKind.Reference, CancellationToken.None));
   }
}
