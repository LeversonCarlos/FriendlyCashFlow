using CashFlow.Application.Abstractions;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Patterns;

/// <summary>
/// Descriptions already used in the workspace that match what is being typed, most used first,
/// each with its category and the account of the last time it was used. The value comes only for
/// what costs the same every time: a bill of a fixed amount, not a purchase that is never equal.
/// </summary>
public sealed record SuggestPatternsQuery(EntryType Type, string? Text = null, int Limit = 10) : IQuery<IReadOnlyList<PatternSuggestion>>;

/// <param name="UsualValue">The value its latest entries repeat; absent when they differ or are too few to tell.</param>
/// <param name="LastAccountId">The account of its latest entry.</param>
public sealed record PatternSuggestion(
   long Id, string Text, long CategoryId, string? CategoryText, int Count, decimal? UsualValue, long? LastAccountId);

internal sealed class SuggestPatternsHandler(IAppDbContext db, Lookups lookups) : IRequestHandler<SuggestPatternsQuery, IReadOnlyList<PatternSuggestion>>
{
   /// <summary>How many of the latest entries must carry the same value for it to be suggested.</summary>
   public const int UsesThatRepeat = 3;

   public async Task<IReadOnlyList<PatternSuggestion>> Handle(SuggestPatternsQuery request, CancellationToken ct)
   {
      var type = (short)request.Type;
      var query = db.Patterns.AsNoTracking().Where(x => x.Type == type);
      foreach (var term in (request.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(8))
         query = query.Where(x => x.Text.Contains(term));

      var patterns = await query.OrderByDescending(x => x.Count).ThenBy(x => x.Text).Take(Math.Clamp(request.Limit, 1, 50)).ToListAsync(ct);
      if (patterns.Count == 0) return [];

      // The latest entries of each pattern, by the day they are due: one read for all of them.
      var patternIds = patterns.Select(x => x.PatternID).ToArray();
      var latest = await db.Patterns.AsNoTracking()
         .Where(pattern => patternIds.Contains(pattern.PatternID))
         .SelectMany(pattern => db.Entries
            .Where(x => x.PatternID == pattern.PatternID)
            .OrderByDescending(x => x.DueDate).ThenByDescending(x => x.EntryID)
            .Take(UsesThatRepeat)
            .Select(x => new { pattern.PatternID, x.EntryValue, x.AccountID, x.DueDate, x.EntryID }))
         .ToListAsync(ct);
      var uses = latest.OrderByDescending(x => x.DueDate).ThenByDescending(x => x.EntryID).ToLookup(x => x.PatternID);

      var categories = await lookups.CategoriesAsync(ct);
      return [.. patterns.Select(pattern =>
      {
         var recent = uses[pattern.PatternID].ToList();
         var repeats = recent.Count == UsesThatRepeat && recent.All(x => x.EntryValue == recent[0].EntryValue);
         return new PatternSuggestion(
            pattern.PatternID, pattern.Text, pattern.CategoryID, categories.GetValueOrDefault(pattern.CategoryID)?.HierarchyText,
            pattern.Count, repeats ? recent[0].EntryValue : null, recent.FirstOrDefault()?.AccountID);
      })];
   }
}
