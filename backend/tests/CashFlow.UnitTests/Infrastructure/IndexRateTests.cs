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

public class BancoCentralIndexSourceTests
{
   private sealed class Answer(HttpStatusCode status, string body) : HttpMessageHandler
   {
      public List<HttpRequestMessage> Requests { get; } = [];

      protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
      {
         Requests.Add(request);
         return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
      }
   }

   private static (BancoCentralIndexSource Source, Answer Handler) Source(HttpStatusCode status, string body)
   {
      var handler = new Answer(status, body);
      return (new BancoCentralIndexSource(new HttpClient(handler) { BaseAddress = new Uri(BancoCentralIndexSource.BaseAddress) }), handler);
   }

   [Fact]
   public async Task The_series_is_read_in_the_format_the_bank_publishes_it()
   {
      var (source, handler) = Source(HttpStatusCode.OK,
         """[{"data":"01/01/1995","valor":"1.70"},{"data":"01/02/1995","valor":"1.02"},{"data":"sem data","valor":"9"},{"data":"01/03/1995","valor":"-0.21"}]""");

      var readings = await source.FetchAsync(IndexRate.Ipca, CancellationToken.None);

      Assert.Equal([new IndexReading(1995, 1, 1.70m), new IndexReading(1995, 2, 1.02m), new IndexReading(1995, 3, -0.21m)], readings);
      // The request says which series and nothing else: no credentials, no cookies, nothing about a user.
      var request = Assert.Single(handler.Requests);
      Assert.Equal("https://api.bcb.gov.br/dados/serie/bcdata.sgs.433/dados?formato=json", request.RequestUri!.ToString());
      Assert.Null(request.Headers.Authorization);
      Assert.False(request.Headers.Contains("Cookie"));
      Assert.Null(request.Content);
   }

   [Fact]
   public async Task The_interbank_rate_is_another_series()
   {
      var (source, handler) = Source(HttpStatusCode.OK, """[{"data":"01/12/2025","valor":"1.16"}]""");

      Assert.Equal([new IndexReading(2025, 12, 1.16m)], await source.FetchAsync(IndexRate.Cdi, CancellationToken.None));
      Assert.EndsWith("bcdata.sgs.4391/dados?formato=json", handler.Requests[0].RequestUri!.ToString());
   }

   [Fact]
   public async Task An_answer_that_is_not_the_series_is_a_failure_not_an_empty_index()
   {
      await Assert.ThrowsAsync<HttpRequestException>(() => Source(HttpStatusCode.BadGateway, "").Source.FetchAsync(IndexRate.Ipca, CancellationToken.None));
      await Assert.ThrowsAsync<InvalidDataException>(() => Source(HttpStatusCode.OK, "[]").Source.FetchAsync(IndexRate.Ipca, CancellationToken.None));
      await Assert.ThrowsAnyAsync<Exception>(() => Source(HttpStatusCode.OK, "<html>manutenção</html>").Source.FetchAsync(IndexRate.Ipca, CancellationToken.None));
      await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Source(HttpStatusCode.OK, "[]").Source.FetchAsync("SELIC", CancellationToken.None));
   }
}
