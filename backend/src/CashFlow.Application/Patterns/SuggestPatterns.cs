using CashFlow.Application.Abstractions;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Patterns;

/// <summary>
/// Descriptions already used in the workspace that match what is being typed, most used first,
/// each with its category and the value and account of the last time it was used.
/// </summary>
public sealed record SuggestPatternsQuery(EntryType Type, string? Text = null, int Limit = 10) : IQuery<IReadOnlyList<PatternSuggestion>>;

public sealed record PatternSuggestion(
   long Id, string Text, long CategoryId, string? CategoryText, int Count, decimal? LastValue, long? LastAccountId);

internal sealed class SuggestPatternsHandler(IAppDbContext db, Lookups lookups) : IRequestHandler<SuggestPatternsQuery, IReadOnlyList<PatternSuggestion>>
{
   public async Task<IReadOnlyList<PatternSuggestion>> Handle(SuggestPatternsQuery request, CancellationToken ct)
   {
      var type = (short)request.Type;
      var query = db.Patterns.AsNoTracking().Where(x => x.Type == type);
      foreach (var term in (request.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(8))
         query = query.Where(x => x.Text.Contains(term));

      var patterns = await query.OrderByDescending(x => x.Count).ThenBy(x => x.Text).Take(Math.Clamp(request.Limit, 1, 50)).ToListAsync(ct);
      if (patterns.Count == 0) return [];

      // Last use of each pattern: the highest entry id, then one read for those entries.
      var patternIds = patterns.Select(x => (long?)x.PatternID).ToArray();
      var lastIds = await db.Entries
         .Where(x => patternIds.Contains(x.PatternID))
         .GroupBy(x => x.PatternID)
         .Select(g => g.Max(x => x.EntryID))
         .ToListAsync(ct);
      var lastUse = await db.Entries.AsNoTracking()
         .Where(x => lastIds.Contains(x.EntryID))
         .Select(x => new { x.PatternID, x.EntryValue, x.AccountID })
         .ToDictionaryAsync(x => x.PatternID!.Value, ct);

      var categories = await lookups.CategoriesAsync(ct);
      return [.. patterns.Select(pattern =>
      {
         var last = lastUse.GetValueOrDefault(pattern.PatternID);
         return new PatternSuggestion(
            pattern.PatternID, pattern.Text, pattern.CategoryID, categories.GetValueOrDefault(pattern.CategoryID)?.HierarchyText,
            pattern.Count, last?.EntryValue, last?.AccountID);
      })];
   }
}
