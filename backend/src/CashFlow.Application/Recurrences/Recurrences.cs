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

internal sealed class ExtendOpenSeriesHandler(IAppDbContext db, ICurrentUser user, DateConvention dates) : IRequestHandler<ExtendOpenSeriesCommand, int>
{
   public async Task<int> Handle(ExtendOpenSeriesCommand request, CancellationToken ct)
   {
      var horizon = dates.Today.AddMonths(CreateEntriesHandler.OpenSeriesHorizon).ToDateTime(TimeOnly.MinValue);
      var open = await db.Recurrencies.Where(x => x.Count == 0 && x.EntryDate < horizon).ToListAsync(ct);
      var created = 0;

      foreach (var series in open)
      {
         var last = await db.Entries.Where(x => x.RecurrencyID == series.RecurrencyID).OrderByDescending(x => x.DueDate).FirstOrDefaultAsync(ct);
         if (last is null) continue;
         var category = last.CategoryID.HasValue ? await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == last.CategoryID, ct) : null;

         for (var i = 1; i <= Recurrency.MaxOccurrences; i++)
         {
            var due = LedgerRules.Occurrence(last.DueDate, series.Frequency, i);
            if (due >= horizon) break;
            var next = Entry.Create(user.ResourceId, last.Kind, last.Text, series.EntryValue, due, series.AccountID);
            next.Describe(last.Text, category, category is null ? null : series.PatternID);
            next.JoinSeries(series.RecurrencyID);
            db.Entries.Add(next);
            created++;
         }
      }
      return created;
   }
}
