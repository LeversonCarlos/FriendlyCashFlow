using System.Collections.Concurrent;
using CashFlow.Application.Abstractions;
using CashFlow.Domain.Insights;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CashFlow.Application.Insights;

/// <summary>Variation of an index in one month, in percent (0.56 means 0.56%).</summary>
public readonly record struct IndexReading(int Year, int Month, decimal Rate);

/// <summary>One public index, as the people of its country know it.</summary>
/// <param name="Code">The short name it goes by, shown on the reports and used as its key in the table: IPCA, CPI-U.</param>
/// <param name="Publisher">Who publishes it.</param>
public sealed record EconomicIndex(string Code, string Publisher);

/// <summary>
/// The public economic indices of one currency: which ones there are and where their readings come from.
/// One implementation per country, at the edge (HTTP calls to public APIs that need no key). Supporting
/// another currency is writing another one of these and registering it; nothing else names a country.
/// A request never carries anything about a user or a workspace.
/// </summary>
public interface IEconomicIndexSource
{
   /// <summary>ISO 4217 code of the currency these indices speak of: BRL, USD.</summary>
   string Currency { get; }

   /// <summary>The index of that kind in this currency; null when there is none to offer.</summary>
   EconomicIndex? Of(IndexKind kind);

   /// <summary>
   /// Every month published for the index of that kind, as the variation in the month.
   /// Throws when the source cannot be reached or answers nonsense.
   /// </summary>
   Task<IReadOnlyList<IndexReading>> FetchAsync(IndexKind kind, CancellationToken ct);
}

/// <summary>
/// Keeps the table of index rates in step with the sources, each index at most once a day. A failure is
/// logged and tried again later: the reports go on without the indices.
/// </summary>
public sealed class IndexRateUpdater(IServiceScopeFactory scopes, TimeProvider clock, ILogger<IndexRateUpdater> logger)
{
   private static readonly TimeSpan FreshFor = TimeSpan.FromHours(24);
   private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

   private readonly SemaphoreSlim _gate = new(1, 1);
   private readonly ConcurrentDictionary<(string Currency, IndexKind Kind), DateTimeOffset> _notBefore = new();

   /// <summary>Refreshes the indices of the currencies some workspace is kept in. No other source is ever asked.</summary>
   public async Task EnsureInUseAsync(CancellationToken ct)
   {
      List<string> currencies;
      await using (var scope = scopes.CreateAsyncScope())
      {
         var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
         currencies = await db.Workspaces.IgnoreQueryFilters().Select(x => x.Currency).Distinct().ToListAsync(ct);
      }
      foreach (var currency in currencies)
         foreach (var kind in Enum.GetValues<IndexKind>())
            await EnsureAsync(currency, kind, ct);
   }

   /// <summary>Refreshes one index unless that was done (or attempted) recently.</summary>
   /// <returns>True when the table was refreshed by this call.</returns>
   public async Task<bool> EnsureAsync(string currency, IndexKind kind, CancellationToken ct)
   {
      var key = (currency, kind);
      if (!Due(key)) return false;
      await _gate.WaitAsync(ct);
      try
      {
         if (!Due(key)) return false;
         try
         {
            var written = await RefreshAsync(currency, kind, ct);
            _notBefore[key] = clock.GetUtcNow() + FreshFor;
            if (written > 0) logger.LogInformation("Index rates refreshed ({Currency}, {Kind}): {Count} months written", currency, kind, written);
            return written is not null;
         }
         catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
         {
            _notBefore[key] = clock.GetUtcNow() + RetryAfter;
            logger.LogWarning("The index rates could not be refreshed ({Currency}, {Kind}: {Reason}); reports go on without them",
               currency, kind, exception.GetType().Name);
            return false;
         }
      }
      finally
      {
         _gate.Release();
      }
   }

   /// <summary>Forgets the last refreshes, so the next call goes to the sources again.</summary>
   public void Expire() => _notBefore.Clear();

   private bool Due((string, IndexKind) key) => !_notBefore.TryGetValue(key, out var notBefore) || clock.GetUtcNow() >= notBefore;

   /// <returns>How many months were written; null when that currency has no index of that kind.</returns>
   private async Task<int?> RefreshAsync(string currency, IndexKind kind, CancellationToken ct)
   {
      await using var scope = scopes.CreateAsyncScope();
      var source = scope.ServiceProvider.GetServices<IEconomicIndexSource>().FirstOrDefault(x => x.Currency == currency);
      if (source?.Of(kind) is not { } index) return null;

      var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
      var readings = await source.FetchAsync(kind, ct);
      var known = await db.IndexRates.Where(x => x.IndexCode == index.Code).ToDictionaryAsync(x => ((int)x.Year, (int)x.Month), ct);
      foreach (var reading in readings.Where(Plausible).GroupBy(x => (x.Year, x.Month)).Select(g => g.Last()))
      {
         if (!known.TryGetValue((reading.Year, reading.Month), out var row)) db.IndexRates.Add(IndexRate.Of(index.Code, reading.Year, reading.Month, reading.Rate));
         else if (row.Rate != reading.Rate) row.Change(reading.Rate);
      }
      return await db.SaveChangesAsync(ct);
   }

   // The source is public data read over the network: what does not look like a monthly percentage is left out.
   private static bool Plausible(IndexReading reading) =>
      reading.Year is >= 1990 and <= 2200 && reading.Month is >= 1 and <= 12 && reading.Rate is > -50m and < 100m;
}

/// <summary>
/// The index rates the reports use: those of the currency the workspace is kept in, read from the table
/// and fetched on first use when it is still empty.
/// </summary>
public sealed class IndexRates(IAppDbContext db, ICurrentUser user, IEnumerable<IEconomicIndexSource> sources, IndexRateUpdater updater)
{
   private readonly Dictionary<IndexKind, IndexSeries?> _loaded = [];
   private string? _currency;

   /// <returns>Null when the currency of the workspace has no index of that kind here, or its source was never reached.</returns>
   public async Task<IndexSeries?> SeriesAsync(IndexKind kind, CancellationToken ct)
   {
      if (_loaded.TryGetValue(kind, out var series)) return series;

      _currency ??= await db.Workspaces.AsNoTracking().Where(x => x.ResourceID == user.ResourceId).Select(x => x.Currency).FirstOrDefaultAsync(ct)
         ?? string.Empty;
      if (sources.FirstOrDefault(x => x.Currency == _currency)?.Of(kind) is not { } index) return _loaded[kind] = null;

      var rows = await ReadAsync(index.Code, ct);
      if (rows.Count == 0 && await updater.EnsureAsync(_currency, kind, ct)) rows = await ReadAsync(index.Code, ct);
      return _loaded[kind] = rows.Count == 0 ? null : new IndexSeries(rows, index.Code);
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

   public IndexSeries(IEnumerable<IndexReading> readings, string code = "")
   {
      Code = code;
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

   /// <summary>The short name of the index: what a report says the amounts were corrected by.</summary>
   public string Code { get; }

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
