using CashFlow.Application.Abstractions;
using CashFlow.Domain.Insights;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CashFlow.Application.Insights;

/// <summary>Variation of an index in one month, in percent (0.56 means 0.56%).</summary>
public readonly record struct IndexReading(int Year, int Month, decimal Rate);

/// <summary>
/// Where the public economic indices come from. Implemented at the edge (an HTTP call to a public API).
/// The request never carries anything about a user or a workspace.
/// </summary>
public interface IIndexRateSource
{
   /// <summary>Every month published for the index. Throws when the source cannot be reached or answers nonsense.</summary>
   Task<IReadOnlyList<IndexReading>> FetchAsync(string indexCode, CancellationToken ct);
}

/// <summary>
/// Keeps the table of index rates in step with the source, at most once a day. A failure is logged and
/// tried again later: the reports go on without the indices.
/// </summary>
public sealed class IndexRateUpdater(IServiceScopeFactory scopes, TimeProvider clock, ILogger<IndexRateUpdater> logger)
{
   public static readonly string[] Indices = [IndexRate.Ipca, IndexRate.Cdi];

   private static readonly TimeSpan FreshFor = TimeSpan.FromHours(24);
   private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

   private readonly SemaphoreSlim _gate = new(1, 1);
   private DateTimeOffset _notBefore = DateTimeOffset.MinValue;

   /// <summary>Refreshes the table unless that was done (or attempted) recently.</summary>
   /// <returns>True when the table was refreshed by this call.</returns>
   public async Task<bool> EnsureAsync(CancellationToken ct)
   {
      if (clock.GetUtcNow() < _notBefore) return false;
      await _gate.WaitAsync(ct);
      try
      {
         if (clock.GetUtcNow() < _notBefore) return false;
         try
         {
            var written = await RefreshAsync(ct);
            _notBefore = clock.GetUtcNow() + FreshFor;
            if (written > 0) logger.LogInformation("Index rates refreshed: {Count} months written", written);
            return true;
         }
         catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
         {
            _notBefore = clock.GetUtcNow() + RetryAfter;
            logger.LogWarning("The index rates could not be refreshed ({Reason}); reports go on without them", exception.GetType().Name);
            return false;
         }
      }
      finally
      {
         _gate.Release();
      }
   }

   /// <summary>Forgets the last refresh, so the next call goes to the source again.</summary>
   public void Expire() => _notBefore = DateTimeOffset.MinValue;

   private async Task<int> RefreshAsync(CancellationToken ct)
   {
      await using var scope = scopes.CreateAsyncScope();
      var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
      var source = scope.ServiceProvider.GetRequiredService<IIndexRateSource>();
      foreach (var code in Indices)
      {
         var readings = await source.FetchAsync(code, ct);
         var known = await db.IndexRates.Where(x => x.IndexCode == code).ToDictionaryAsync(x => ((int)x.Year, (int)x.Month), ct);
         foreach (var reading in readings.Where(Plausible).GroupBy(x => (x.Year, x.Month)).Select(g => g.Last()))
         {
            if (!known.TryGetValue((reading.Year, reading.Month), out var row)) db.IndexRates.Add(IndexRate.Of(code, reading.Year, reading.Month, reading.Rate));
            else if (row.Rate != reading.Rate) row.Change(reading.Rate);
         }
      }
      return await db.SaveChangesAsync(ct);
   }

   // The source is public data read over the network: what does not look like a monthly percentage is left out.
   private static bool Plausible(IndexReading reading) =>
      reading.Year is >= 1990 and <= 2200 && reading.Month is >= 1 and <= 12 && reading.Rate is > -50m and < 100m;
}

/// <summary>The index rates the reports use, read from the table; filled on first use when it is still empty.</summary>
public sealed class IndexRates(IAppDbContext db, IndexRateUpdater updater)
{
   private readonly Dictionary<string, IndexSeries?> _loaded = [];

   /// <returns>Null when the index is not available: the source was never reached.</returns>
   public async Task<IndexSeries?> SeriesAsync(string indexCode, CancellationToken ct)
   {
      if (_loaded.TryGetValue(indexCode, out var series)) return series;
      var rows = await ReadAsync(indexCode, ct);
      if (rows.Count == 0 && await updater.EnsureAsync(ct)) rows = await ReadAsync(indexCode, ct);
      return _loaded[indexCode] = rows.Count == 0 ? null : new IndexSeries(rows);
   }

   private async Task<List<IndexReading>> ReadAsync(string indexCode, CancellationToken ct) =>
      [.. (await db.IndexRates.AsNoTracking().Where(x => x.IndexCode == indexCode).Select(x => new { x.Year, x.Month, x.Rate }).ToListAsync(ct))
         .Select(x => new IndexReading(x.Year, x.Month, x.Rate))];
}

/// <summary>The monthly variations of one index and the arithmetic done with them.</summary>
public sealed class IndexSeries
{
   private readonly Dictionary<(int Year, int Month), decimal> _rates;
   private readonly Dictionary<(int Year, int Month), double> _level = [];
   private readonly double _lastLevel;

   public IndexSeries(IEnumerable<IndexReading> readings)
   {
      _rates = readings.ToDictionary(x => (x.Year, x.Month), x => x.Rate);
      var level = 1d;
      foreach (var month in _rates.Keys.Order())
      {
         level *= 1 + (double)_rates[month] / 100;
         _level[month] = level;
      }
      _lastLevel = level;
      (ReferenceYear, ReferenceMonth) = _rates.Keys.Max();
      First = _rates.Keys.Min();
   }

   /// <summary>The last month published: "real" amounts are in the money of this month.</summary>
   public int ReferenceYear { get; }
   public int ReferenceMonth { get; }
   private (int Year, int Month) First { get; }

   /// <summary>Variation accumulated over the given months, as a fraction (0.0483 = 4.83%); null when none of them is published.</summary>
   public decimal? Accumulated(IEnumerable<DateTime> months)
   {
      var factor = 1d;
      var any = false;
      foreach (var month in months)
      {
         if (!_rates.TryGetValue((month.Year, month.Month), out var rate)) continue;
         factor *= 1 + (double)rate / 100;
         any = true;
      }
      return any ? Math.Round((decimal)(factor - 1), 4) : null;
   }

   /// <summary>
   /// What an amount of that month is worth in the money of the reference month. Months after the reference
   /// are not corrected; months before the series began are corrected by the whole series.
   /// </summary>
   public decimal ToReference(DateTime month, decimal amount)
   {
      var key = (month.Year, month.Month);
      if (_level.TryGetValue(key, out var level)) return amount * (decimal)(_lastLevel / level);
      return key.CompareTo(First) < 0 ? amount * (decimal)_lastLevel : amount;
   }
}
