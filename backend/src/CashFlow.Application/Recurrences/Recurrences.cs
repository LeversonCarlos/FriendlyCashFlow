using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Recurrences;

/// <param name="Total">Occurrences recorded so far (paid and pending).</param>
/// <param name="Remaining">Occurrences still pending.</param>
/// <param name="MonthlyValue">What the series weighs per month, whatever its frequency.</param>
/// <param name="RemainingValue">Sum still to be paid; for open-ended series, only what is already scheduled.</param>
public sealed record RecurrenceDto(
   long Id, string Text, EntryType Type, long? CategoryId, string? CategoryText, long AccountId, string? AccountText,
   RecurrenceType Frequency, bool OpenEnded, decimal Value, decimal MonthlyValue,
   int Total, int Remaining, decimal RemainingValue, DateOnly? NextDueDate, DateOnly LastDueDate);

/// <summary>Installment plans and fixed bills of the workspace.</summary>
/// <param name="ActiveOnly">Only series that still have pending occurrences.</param>
public sealed record ListRecurrencesQuery(bool ActiveOnly = true) : IQuery<IReadOnlyList<RecurrenceDto>>;

/// <summary>Stops a series: pending occurrences from today on are removed and nothing else is scheduled.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record EndRecurrenceCommand(long Id) : ICommand<Unit>;

/// <summary>
/// Reviews a series: how many occurrences it has and what the ones still open are worth.
/// Occurrences already settled are never touched.
/// </summary>
/// <param name="Count">Total of occurrences, settled ones included; 0 makes the series open-ended. Omitted keeps it.</param>
/// <param name="Value">New value of the occurrences still open. Omitted keeps it.</param>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ChangeRecurrenceCommand(long Id, int? Count = null, decimal? Value = null) : ICommand<Unit>;

/// <summary>Keeps open-ended series scheduled one year ahead. Safe to run at any time.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ExtendOpenSeriesCommand : ICommand<int>;

internal sealed class ListRecurrencesHandler(IAppDbContext db, Lookups lookups) : IRequestHandler<ListRecurrencesQuery, IReadOnlyList<RecurrenceDto>>
{
   public async Task<IReadOnlyList<RecurrenceDto>> Handle(ListRecurrencesQuery request, CancellationToken ct)
   {
      var progress = await db.Entries
         .Where(x => x.RecurrencyID != null)
         .GroupBy(x => x.RecurrencyID!.Value)
         .Select(g => new
         {
            RecurrencyID = g.Key,
            Total = g.Count(),
            Remaining = g.Count(x => !x.Paid),
            RemainingValue = g.Sum(x => x.Paid ? 0m : x.EntryValue),
            NextDue = g.Min(x => x.Paid ? null : (DateTime?)x.DueDate),
            LastDue = g.Max(x => x.DueDate)
         })
         .ToDictionaryAsync(x => x.RecurrencyID, ct);

      var series = await db.Recurrencies.AsNoTracking()
         .Join(db.Patterns, r => r.PatternID, p => p.PatternID, (r, p) => new { Series = r, p.Text, p.CategoryID, PatternType = p.Type })
         .ToListAsync(ct);
      var accounts = await lookups.AccountsAsync(ct);
      var categories = await lookups.CategoriesAsync(ct);

      return [.. series
         .Where(x => progress.ContainsKey(x.Series.RecurrencyID))
         .Select(x => (Row: x, Progress: progress[x.Series.RecurrencyID]))
         .Where(x => !request.ActiveOnly || x.Progress.Remaining > 0)
         .OrderBy(x => x.Progress.NextDue ?? DateTime.MaxValue).ThenBy(x => x.Row.Text)
         .Select(x => new RecurrenceDto(
            x.Row.Series.RecurrencyID, x.Row.Text, (EntryType)x.Row.PatternType,
            x.Row.CategoryID, categories.GetValueOrDefault(x.Row.CategoryID)?.HierarchyText,
            x.Row.Series.AccountID, accounts.GetValueOrDefault(x.Row.Series.AccountID)?.Text,
            x.Row.Series.Frequency, x.Row.Series.IsOpenEnded, x.Row.Series.EntryValue,
            LedgerRules.MonthlyEquivalent(x.Row.Series.EntryValue, x.Row.Series.Frequency),
            x.Progress.Total, x.Progress.Remaining, x.Progress.RemainingValue,
            DateConvention.ToDate(x.Progress.NextDue), DateConvention.ToDate(x.Progress.LastDue)))];
   }
}

internal sealed class EndRecurrenceHandler(IAppDbContext db, AuditTrail audit, DateConvention dates) : IRequestHandler<EndRecurrenceCommand, Unit>
{
   public async Task<Unit> Handle(EndRecurrenceCommand request, CancellationToken ct)
   {
      var series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == request.Id, ct) ?? throw Errors.NotFound("Recorrência");
      var today = dates.Today.ToDateTime(TimeOnly.MinValue);
      var entries = await db.Entries.Where(x => x.RecurrencyID == request.Id).ToListAsync(ct);
      var pending = entries.Where(x => !x.Paid && x.DueDate >= today).ToList();

      db.Entries.RemoveRange(pending);
      series.Close(entries.Count - pending.Count);
      audit.Record("recurrence.end", series.RecurrencyID, Loc.T("{0} lançamentos futuros removidos", pending.Count));
      return Unit.Value;
   }
}

internal sealed class ChangeRecurrenceHandler(IAppDbContext db, SeriesScheduler scheduler, AuditTrail audit)
   : IRequestHandler<ChangeRecurrenceCommand, Unit>
{
   public async Task<Unit> Handle(ChangeRecurrenceCommand request, CancellationToken ct)
   {
      var series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == request.Id, ct) ?? throw Errors.NotFound("Recorrência");
      var entries = await db.Entries.Where(x => x.RecurrencyID == request.Id).OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).ToListAsync(ct);
      if (entries.Count == 0) throw Errors.NotFound("Recorrência");

      if (request.Value is { } value && value != series.EntryValue)
      {
         series.Reprice(value);
         foreach (var entry in entries.Where(x => !x.Paid)) entry.ChangeValue(series.EntryValue);
      }

      var added = 0;
      var removed = 0;
      if (request.Count is { } count && count != series.Count)
      {
         series.Resize(count);
         if (count == 0) added = await scheduler.AppendAsync(series, entries[^1], (_, due) => due >= scheduler.Horizon, ct);
         else if (count > entries.Count) added = await scheduler.AppendAsync(series, entries[^1], (number, _) => number > count - entries.Count, ct);
         else
         {
            // The series shrinks from its end, and what was settled happened: it is not taken back from here.
            var surplus = entries.Skip(count).ToList();
            if (surplus.Any(x => x.Paid)) throw Errors.Validation("count", "Não é possível reduzir para {0}: há lançamentos já pagos depois desse número.", count);
            db.Entries.RemoveRange(surplus);
            removed = surplus.Count;
         }
      }

      audit.Record("recurrence.change", series.RecurrencyID,
         Loc.T("{0} · {1} lançamentos criados, {2} removidos", Loc.Money(series.EntryValue), added, removed));
      return Unit.Value;
   }
}

internal sealed class ExtendOpenSeriesHandler(IAppDbContext db, SeriesScheduler scheduler) : IRequestHandler<ExtendOpenSeriesCommand, int>
{
   public async Task<int> Handle(ExtendOpenSeriesCommand request, CancellationToken ct)
   {
      var horizon = scheduler.Horizon;
      var open = await db.Recurrencies.Where(x => x.Count == 0 && x.EntryDate < horizon).ToListAsync(ct);
      var created = 0;

      foreach (var series in open)
      {
         var last = await db.Entries.Where(x => x.RecurrencyID == series.RecurrencyID).OrderByDescending(x => x.DueDate).FirstOrDefaultAsync(ct);
         if (last is not null) created += await scheduler.AppendAsync(series, last, (_, due) => due >= horizon, ct);
      }
      return created;
   }
}

/// <summary>Adds occurrences to the end of a series, shaped like its last one.</summary>
public sealed class SeriesScheduler(IAppDbContext db, ICurrentUser user, DateConvention dates)
{
   /// <summary>How far ahead an open-ended series is kept scheduled.</summary>
   public DateTime Horizon => dates.Today.AddMonths(CreateEntriesHandler.OpenSeriesHorizon).ToDateTime(TimeOnly.MinValue);

   /// <param name="stop">Given the number of the new occurrence (from 1) and its due date, tells that the series ends before it.</param>
   public async Task<int> AppendAsync(Recurrency series, Entry last, Func<int, DateTime, bool> stop, CancellationToken ct)
   {
      var category = last.CategoryID.HasValue ? await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == last.CategoryID, ct) : null;
      var created = 0;

      for (var number = 1; number <= Recurrency.MaxOccurrences; number++)
      {
         var due = LedgerRules.Occurrence(last.DueDate, series.Frequency, number);
         if (stop(number, due)) break;
         var next = Entry.Create(user.ResourceId, last.Kind, last.Text, series.EntryValue, due, series.AccountID);
         next.Describe(last.Text, category, category is null ? null : series.PatternID);
         next.JoinSeries(series.RecurrencyID);
         db.Entries.Add(next);
         created++;
      }
      return created;
   }
}
