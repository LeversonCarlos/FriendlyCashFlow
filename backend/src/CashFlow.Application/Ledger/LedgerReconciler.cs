using CashFlow.Application.Abstractions;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Ledger;

public sealed class LedgerChanges
{
   private readonly HashSet<(long AccountId, DateTime Month)> _months = [];
   private readonly HashSet<long> _patterns = [];
   private readonly HashSet<long> _series = [];
   private readonly List<Entry> _inserted = [];

   public bool Paused { get; private set; }
   public bool IsEmpty => _months.Count == 0 && _patterns.Count == 0 && _series.Count == 0 && _inserted.Count == 0;

   public void Stale(long? accountId, DateTime searchDate, long? patternId, long? recurrencyId)
   {
      if (accountId is > 0) _months.Add((accountId.Value, LedgerRules.MonthOf(searchDate)));
      if (patternId is > 0) _patterns.Add(patternId.Value);
      if (recurrencyId is > 0) _series.Add(recurrencyId.Value);
   }

   public void Inserted(Entry entry) => _inserted.Add(entry);

   internal Snapshot Take()
   {
      var snapshot = new Snapshot([.. _months], [.. _patterns], [.. _series], [.. _inserted]);
      _months.Clear();
      _patterns.Clear();
      _series.Clear();
      _inserted.Clear();
      return snapshot;
   }

   internal IDisposable Pause()
   {
      Paused = true;
      return new Resume(this);
   }

   internal sealed record Snapshot(
      IReadOnlyList<(long AccountId, DateTime Month)> Months, IReadOnlyList<long> Patterns, IReadOnlyList<long> Series, IReadOnlyList<Entry> Inserted);

   private sealed class Resume(LedgerChanges owner) : IDisposable
   {
      public void Dispose() => owner.Paused = false;
   }
}

public sealed class LedgerReconciler(IAppDbContext db, LedgerChanges changes, ICurrentUser user)
{
   public async Task ReconcileAsync(CancellationToken ct = default)
   {
      if (changes.IsEmpty) return;
      var snapshot = changes.Take();
      using var pause = changes.Pause();

      foreach (var entry in snapshot.Inserted) entry.PlaceInOrder();
      await db.SaveChangesAsync(ct);

      await RecountPatternsAsync(snapshot.Patterns, ct);
      await RenumberSeriesAsync(snapshot.Series, ct);
      await RebuildBalancesAsync(snapshot.Months, ct);
      await db.SaveChangesAsync(ct);
   }

   /// <summary>Version 6 removes a pattern that is no longer used.</summary>
   private async Task RecountPatternsAsync(IReadOnlyList<long> patternIds, CancellationToken ct)
   {
      foreach (var ids in patternIds.Chunk(1000))
      {
         var uses = await db.Entries
            .Where(x => x.PatternID != null && ids.Contains(x.PatternID.Value))
            .GroupBy(x => x.PatternID!.Value)
            .Select(g => new { PatternID = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PatternID, x => x.Count, ct);
         foreach (var pattern in await db.Patterns.Where(x => ids.Contains(x.PatternID)).ToListAsync(ct))
         {
            if (uses.TryGetValue(pattern.PatternID, out var count)) pattern.UsedBy(count);
            else db.Patterns.Remove(pattern);
         }
      }
   }

   private async Task RenumberSeriesAsync(IReadOnlyList<long> recurrencyIds, CancellationToken ct)
   {
      foreach (var ids in recurrencyIds.Chunk(500))
      {
         var entries = await db.Entries
            .Where(x => x.RecurrencyID != null && ids.Contains(x.RecurrencyID.Value))
            // Installments are numbered by due date, whenever they were paid.
            .OrderBy(x => x.DueDate).ThenBy(x => x.EntryID)
            .ToListAsync(ct);
         foreach (var recurrency in await db.Recurrencies.Where(x => ids.Contains(x.RecurrencyID)).ToListAsync(ct))
         {
            var series = entries.Where(x => x.RecurrencyID == recurrency.RecurrencyID).ToList();
            if (series.Count == 0)
            {
               db.Recurrencies.Remove(recurrency);
               continue;
            }
            for (var i = 0; i < series.Count; i++) series[i].NumberInSeries(i + 1, series.Count);
            recurrency.ScheduledUntil(series.Max(x => x.DueDate));
         }
      }
   }

   private async Task RebuildBalancesAsync(IReadOnlyList<(long AccountId, DateTime Month)> months, CancellationToken ct)
   {
      foreach (var account in months.GroupBy(x => x.AccountId))
      {
         var accountId = account.Key;
         var from = account.Min(x => x.Month);
         var to = account.Max(x => x.Month).AddMonths(1);

         var sums = await db.Entries
            .Where(x => x.AccountID == accountId && x.SearchDate >= from && x.SearchDate < to)
            .GroupBy(x => new { x.SearchDate.Year, x.SearchDate.Month })
            .Select(g => new
            {
               g.Key.Year,
               g.Key.Month,
               Total = g.Sum(x => x.Type == (short)EntryType.Income ? x.EntryValue : -x.EntryValue),
               Paid = g.Sum(x => !x.Paid ? 0m : x.Type == (short)EntryType.Income ? x.EntryValue : -x.EntryValue)
            })
            .ToListAsync(ct);
         var existing = await db.Balances.Where(x => x.AccountID == accountId && x.Date >= from && x.Date < to).ToListAsync(ct);

         foreach (var month in account.Select(x => x.Month).Distinct())
         {
            var sum = sums.FirstOrDefault(x => x.Year == month.Year && x.Month == month.Month);
            var balance = existing.FirstOrDefault(x => x.Date == month);
            if (balance is null)
            {
               if (sum is null) continue;
               balance = Balance.For(user.ResourceId, accountId, month);
               db.Balances.Add(balance);
            }
            balance.Set(sum?.Total ?? 0m, sum?.Paid ?? 0m);
         }
      }
   }
}
