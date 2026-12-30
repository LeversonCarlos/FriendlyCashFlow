using System.Globalization;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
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

/// <summary>Series that are over, the latest to end first, a page at a time.</summary>
/// <param name="Text">Words to find in the description, the category or the account; all of them must be there.</param>
public sealed record ListEndedRecurrencesQuery(int Skip = 0, int Take = 20, string? Text = null) : IQuery<EndedRecurrencesDto>;

/// <param name="Total">How many series are over and match what was asked, whatever the page.</param>
public sealed record EndedRecurrencesDto(int Total, IReadOnlyList<RecurrenceDto> Items);

/// <summary>
/// Bills that came almost every month of the last year, once a month, and are not a series without end:
/// what could be scheduled by itself from now on.
/// </summary>
public sealed record SuggestFixedBillsQuery : IQuery<IReadOnlyList<FixedBillSuggestion>>;

/// <param name="Months">In how many of the last twelve months it came.</param>
/// <param name="Value">What its latest entry is worth: the value the next ones are scheduled with.</param>
/// <param name="RecurrenceId">The series its latest entry belongs to, when it belongs to one.</param>
public sealed record FixedBillSuggestion(
   long PatternId, string Text, EntryType Type, long? CategoryId, string? CategoryText, long AccountId, string? AccountText,
   int Months, decimal Value, DateOnly LastDueDate, long? RecurrenceId);

/// <summary>
/// Makes a bill go on by itself, from its latest entry: the series that entry belongs to loses its end,
/// or a monthly series without end starts at it.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record MakeFixedBillCommand(long PatternId) : ICommand<Unit>;

/// <summary>Stops a series: pending occurrences from today on are removed and nothing else is scheduled.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record EndRecurrenceCommand(long Id) : ICommand<Unit>;

/// <summary>
/// Reviews a series: how many occurrences it has, and what the ones still open are called and worth, which
/// category they belong to, which account they fall on and on which day. Occurrences already settled are never touched.
/// </summary>
/// <param name="Count">Total of occurrences, settled ones included; 0 makes the series open-ended. Omitted keeps it.</param>
/// <param name="Value">New value of the occurrences still open. Omitted keeps it.</param>
/// <param name="CategoryId">New category of the occurrences still open and of the ones to come. Omitted keeps it.</param>
/// <param name="AccountId">New account of the occurrences still open and of the ones to come. Omitted keeps it.</param>
/// <param name="Text">New description of the occurrences still open and of the ones to come. Omitted keeps it.</param>
/// <param name="DueDate">New due date of the first occurrence still open; the ones after it follow, each in its place. Omitted keeps them.</param>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ChangeRecurrenceCommand(
   long Id, int? Count = null, decimal? Value = null, long? CategoryId = null, long? AccountId = null, string? Text = null, DateOnly? DueDate = null) : ICommand<Unit>;

/// <summary>Keeps open-ended series scheduled three months ahead. Safe to run at any time.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record ExtendOpenSeriesCommand : ICommand<int>;

internal sealed class ListRecurrencesHandler(IAppDbContext db, Lookups lookups) : IRequestHandler<ListRecurrencesQuery, IReadOnlyList<RecurrenceDto>>
{
   public async Task<IReadOnlyList<RecurrenceDto>> Handle(ListRecurrencesQuery request, CancellationToken ct) =>
      [.. (await ReadAsync(db, lookups, ct)).Where(x => !request.ActiveOnly || x.Remaining > 0)];

   /// <summary>Every series: what is running first, by what comes next; then what is over, the latest to end first.</summary>
   internal static async Task<List<RecurrenceDto>> ReadAsync(IAppDbContext db, Lookups lookups, CancellationToken ct)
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
         .OrderBy(x => x.Progress.NextDue ?? DateTime.MaxValue).ThenByDescending(x => x.Progress.LastDue).ThenBy(x => x.Row.Text)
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

internal sealed class ListEndedRecurrencesHandler(IAppDbContext db, Lookups lookups) : IRequestHandler<ListEndedRecurrencesQuery, EndedRecurrencesDto>
{
   public const int LargestPage = 100;

   public async Task<EndedRecurrencesDto> Handle(ListEndedRecurrencesQuery request, CancellationToken ct)
   {
      var terms = (request.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
      var ended = (await ListRecurrencesHandler.ReadAsync(db, lookups, ct))
         .Where(x => x.Remaining == 0 && terms.All(term => Has(x.Text, term) || Has(x.CategoryText, term) || Has(x.AccountText, term)))
         .ToList();
      return new EndedRecurrencesDto(ended.Count, [.. ended.Skip(Math.Max(0, request.Skip)).Take(Math.Clamp(request.Take, 1, LargestPage))]);
   }

   /// <summary>Whatever the case and the accents it was typed with.</summary>
   private static bool Has(string? text, string term) =>
      text is not null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}

internal sealed class SuggestFixedBillsHandler(IAppDbContext db, Lookups lookups, SeriesScheduler scheduler)
   : IRequestHandler<SuggestFixedBillsQuery, IReadOnlyList<FixedBillSuggestion>>
{
   /// <summary>The months looked at, ending at the one before the current.</summary>
   public const int MonthsWatched = 12;

   /// <summary>In how many of them a bill must have come.</summary>
   public const int MonthsPresent = 10;

   /// <summary>A bill comes once a month; now and then two fall in the same one. More than that is shopping, not a bill.</summary>
   public const int SpareEntries = 2;

   public async Task<IReadOnlyList<FixedBillSuggestion>> Handle(SuggestFixedBillsQuery request, CancellationToken ct)
   {
      var end = scheduler.ThisMonth;
      var start = end.AddMonths(-MonthsWatched);
      var uses = await db.Entries
         .InUse(db.Accounts)
         .Where(x => x.PatternID != null && x.DueDate >= start && x.DueDate < end)
         .GroupBy(x => new { x.PatternID, x.DueDate.Year, x.DueDate.Month })
         .Select(g => new { g.Key.PatternID, Entries = g.Count() })
         .ToListAsync(ct);
      var months = uses
         .GroupBy(x => x.PatternID!.Value)
         .Where(g => g.Count() >= MonthsPresent && g.Sum(x => x.Entries) <= g.Count() + SpareEntries)
         .ToDictionary(g => g.Key, g => g.Count());
      if (months.Count == 0) return [];

      var ids = months.Keys.ToArray();
      var alreadyFixed = await db.Recurrencies.Where(x => x.Count == 0 && ids.Contains(x.PatternID)).Select(x => x.PatternID).ToListAsync(ct);
      var latest = await db.Patterns.AsNoTracking()
         .Where(pattern => ids.Contains(pattern.PatternID) && !alreadyFixed.Contains(pattern.PatternID))
         .SelectMany(pattern => db.Entries
            .Where(x => x.PatternID == pattern.PatternID)
            .OrderByDescending(x => x.DueDate).ThenByDescending(x => x.EntryID)
            .Take(1)
            .Select(x => new { pattern.PatternID, pattern.Text, pattern.Type, pattern.CategoryID, AccountID = x.AccountID ?? 0, x.EntryValue, x.DueDate, x.RecurrencyID }))
         .ToListAsync(ct);

      var accounts = await lookups.AccountsAsync(ct);
      var categories = await lookups.CategoriesAsync(ct);
      return [.. latest
         .OrderBy(x => x.Text)
         .Select(x => new FixedBillSuggestion(
            x.PatternID, x.Text, (EntryType)x.Type, x.CategoryID, categories.GetValueOrDefault(x.CategoryID)?.HierarchyText,
            x.AccountID, accounts.GetValueOrDefault(x.AccountID)?.Text, months[x.PatternID], x.EntryValue,
            DateConvention.ToDate(x.DueDate), x.RecurrencyID is > 0 ? x.RecurrencyID : null))];
   }
}

internal sealed class MakeFixedBillHandler(IAppDbContext db, SeriesScheduler scheduler, ICurrentUser user, AuditTrail audit)
   : IRequestHandler<MakeFixedBillCommand, Unit>
{
   public async Task<Unit> Handle(MakeFixedBillCommand request, CancellationToken ct)
   {
      var last = await db.Entries
         .Where(x => x.PatternID == request.PatternId)
         .OrderByDescending(x => x.DueDate).ThenByDescending(x => x.EntryID)
         .FirstOrDefaultAsync(ct) ?? throw Errors.NotFound("Descrição");

      Recurrency series;
      List<Entry> entries;
      if (last.RecurrencyID is > 0)
      {
         series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == last.RecurrencyID, ct) ?? throw Errors.NotFound("Recorrência");
         if (series.IsOpenEnded) return Unit.Value;
         entries = await db.Entries.Where(x => x.RecurrencyID == series.RecurrencyID).OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).ToListAsync(ct);
      }
      else
      {
         // Typed month after month until now: the latest one becomes the first of its series.
         series = Recurrency.Start(user.ResourceId, request.PatternId, last.AccountID ?? throw Errors.NotFound("Conta"), last.EntryValue, RecurrenceType.Monthly, 0, last.DueDate, last.DueDate);
         db.Recurrencies.Add(series);
         await db.SaveChangesAsync(ct); // the entries need the id of their series
         last.JoinSeries(series.RecurrencyID);
         entries = [last];
      }

      var added = await scheduler.GoOnAsync(series, entries, ct);
      audit.Record("recurrence.change", series.RecurrencyID,
         Loc.T("{0} · {1} lançamentos criados, {2} removidos", Loc.Money(series.EntryValue), added, 0));
      return Unit.Value;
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

internal sealed class ChangeRecurrenceHandler(IAppDbContext db, SeriesScheduler scheduler, PatternBook patterns, AuditTrail audit, DateConvention dates)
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

      var described = await ShapeAsync(series, entries, request, ct);

      var added = 0;
      var removed = 0;
      if (request.Count is { } count && count != series.Count)
      {
         if (count == 0) added = await scheduler.GoOnAsync(series, entries, ct);
         else if (count > entries.Count)
         {
            series.Resize(count);
            added = await scheduler.AppendAsync(series, entries[^1], (number, _) => number > count - entries.Count, ct, SeriesScheduler.Floor(entries, scheduler.ThisMonth));
         }
         else
         {
            // The series shrinks from its end, and what was settled happened: it is not taken back from here.
            series.Resize(count);
            var surplus = entries.Skip(count).ToList();
            if (surplus.Any(x => x.Paid)) throw Errors.Validation("count", "Não é possível reduzir para {0}: há lançamentos já pagos depois desse número.", count);
            db.Entries.RemoveRange(surplus);
            removed = surplus.Count;
         }
      }

      // New occurrences are shaped like the last one: when that one is settled, it still has what the series left behind.
      if (described is var (text, category) && added > 0)
         foreach (var entry in db.Entries.Local.Where(x => x.RecurrencyID == series.RecurrencyID).Except(entries).ToList())
            entry.Describe(text, category, series.PatternID);

      audit.Record("recurrence.change", series.RecurrencyID,
         Loc.T("{0} · {1} lançamentos criados, {2} removidos", Loc.Money(series.EntryValue), added, removed));
      return Unit.Value;
   }

   /// <summary>
   /// Gives the series, and what is still open in it, another description, category, account or day.
   /// Only what was asked for changes: an occurrence keeps whatever else was changed on it alone.
   /// </summary>
   /// <returns>The description and the category the series went to, when either changed.</returns>
   private async Task<(string Text, Category Category)?> ShapeAsync(Recurrency series, List<Entry> entries, ChangeRecurrenceCommand request, CancellationToken ct)
   {
      var open = entries.Where(x => !x.Paid).ToList();
      var accountId = series.AccountID;
      if (request.AccountId is { } asked && asked != accountId)
      {
         (await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == asked, ct)).InUse("accountId");
         accountId = asked;
         foreach (var entry in open) entry.MoveToAccount(accountId);
      }

      (string Text, Category Category)? described = null;
      long? patternId = null;
      var pattern = await db.Patterns.FirstOrDefaultAsync(x => x.PatternID == series.PatternID, ct);
      var text = request.Text?.Trim() is { Length: > 0 } typed ? typed : pattern?.Text;
      var categoryId = request.CategoryId ?? pattern?.CategoryID;
      if (pattern is not null && (text != pattern.Text || categoryId != pattern.CategoryID))
      {
         var category = await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == categoryId, ct)
            ?? throw Errors.Validation("categoryId", "Categoria não encontrada.");
         if (category.Type != pattern.Type)
            throw Errors.Validation("categoryId", "A categoria escolhida é de outro tipo (receita/despesa).");
         patternId = await patterns.ResolveAsync((EntryType)pattern.Type, category, text!, ct);
         foreach (var entry in open) entry.Describe(text!, category, patternId);
         described = (text!, category);
      }
      series.Retarget(patternId, accountId, series.EntryValue);

      if (request.DueDate is { } due)
      {
         var next = open.FirstOrDefault() ?? throw Errors.Validation("dueDate", "A série não tem lançamento em aberto para mudar de data.");
         if (DateOnly.FromDateTime(next.DueDate) != due)
         {
            next.Reschedule(dates.ToStored(due));
            LedgerRules.Redate(entries, next, series.Frequency);
         }
      }
      return described;
   }
}

internal sealed class ExtendOpenSeriesHandler(IAppDbContext db, SeriesScheduler scheduler) : IRequestHandler<ExtendOpenSeriesCommand, int>
{
   public async Task<int> Handle(ExtendOpenSeriesCommand request, CancellationToken ct)
   {
      var horizon = scheduler.Horizon;
      // A bill of an account taken out of use stops where it is: nothing new is written to that account.
      var open = await db.Recurrencies
         .Where(x => x.Count == 0 && x.EntryDate < horizon && db.Accounts.Any(account => account.AccountID == x.AccountID && account.Active))
         .ToListAsync(ct);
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

   /// <summary>The first day of the current month.</summary>
   public DateTime ThisMonth => new DateOnly(dates.Today.Year, dates.Today.Month, 1).ToDateTime(TimeOnly.MinValue);

   /// <summary>
   /// A series that was over goes on from this month: the months nobody scheduled stay empty.
   /// One still running goes on from its last occurrence, whenever that is.
   /// </summary>
   public static DateTime? Floor(IReadOnlyCollection<Entry> entries, DateTime thisMonth) => entries.All(x => x.Paid) ? thisMonth : null;

   /// <summary>Takes the end away from a series and schedules it as far ahead as one born without end.</summary>
   /// <param name="entries">Its entries, in the order of the schedule.</param>
   public Task<int> GoOnAsync(Recurrency series, IReadOnlyList<Entry> entries, CancellationToken ct)
   {
      series.Resize(0);
      return AppendAsync(series, entries[^1], (_, due) => due >= Horizon, ct, Floor(entries, ThisMonth));
   }

   /// <param name="stop">Given the number of the new occurrence (from 1) and its due date, tells that the series ends before it.</param>
   /// <param name="notBefore">Occurrences that would fall before this day are left out; the series keeps its day of the month.</param>
   public async Task<int> AppendAsync(Recurrency series, Entry last, Func<int, DateTime, bool> stop, CancellationToken ct, DateTime? notBefore = null)
   {
      (await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == series.AccountID, ct)).InUse("accountId");
      var category = last.CategoryID.HasValue ? await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == last.CategoryID, ct) : null;
      var created = 0;
      var skipped = 0;
      if (notBefore is { } floor)
         while (LedgerRules.Occurrence(last.DueDate, series.Frequency, skipped + 1) < floor) skipped++;

      for (var number = 1; number <= Recurrency.MaxOccurrences; number++)
      {
         var due = LedgerRules.Occurrence(last.DueDate, series.Frequency, skipped + number);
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
