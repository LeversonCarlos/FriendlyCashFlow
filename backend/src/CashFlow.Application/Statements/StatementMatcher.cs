using CashFlow.Domain;

namespace CashFlow.Application.Statements;

/// <summary>An entry of the ledger that a statement line may correspond to.</summary>
public sealed record LedgerCandidate(long Id, EntryType Type, decimal Value, string Text);

/// <param name="Status"><c>matched</c>, <c>new</c>, <c>ambiguous</c>, <c>elsewhere</c> or <c>ignored</c>.</param>
/// <param name="ValueDiffers">Matched by description; the statement has another amount.</param>
public sealed record LineMatch(
   int Index, string Status, long? EntryId = null, decimal Similarity = 0, bool ValueDiffers = false,
   IReadOnlyList<(long EntryId, decimal Similarity)>? Candidates = null)
{
   public const string Matched = "matched";
   public const string New = "new";
   public const string Ambiguous = "ambiguous";
   public const string Elsewhere = "elsewhere";
   public const string Ignored = "ignored";
}

/// <summary>
/// Pairs the lines of a statement with the entries already recorded for the same period, one to one:
/// first by equal amount and most similar description, then by description alone when the amount changed.
/// Pure: nothing here touches the database.
/// </summary>
public static class StatementMatcher
{
   /// <summary>Below this, two descriptions are not considered the same thing.</summary>
   public const decimal SameThing = 0.3m;

   /// <summary>What it takes to pair a line with an entry of another amount.</summary>
   public const decimal SameThingOtherAmount = 0.6m;

   /// <param name="likeness">How much an entry of the given text is what the line is about, going by what the workspace knows.</param>
   /// <param name="elsewhere">By position, the lines that are of another account: they only count here when they are clearly recorded here.</param>
   public static IReadOnlyList<LineMatch> Match(
      IReadOnlyList<StatementLine> lines, IReadOnlyList<LedgerCandidate> entries, Func<StatementLine, string, decimal?>? likeness = null,
      Func<int, bool>? elsewhere = null)
   {
      var result = new LineMatch?[lines.Count];
      var tokensOfLine = lines.Select(x => StatementText.Tokens(x.Description)).ToArray();
      var tokensOfEntry = entries.ToDictionary(x => x.Id, x => StatementText.Tokens(x.Text));
      var free = entries.ToDictionary(x => x.Id);

      decimal Score(int line, LedgerCandidate entry) =>
         Math.Max(likeness?.Invoke(lines[line], entry.Text) ?? 0, StatementText.Similarity(tokensOfLine[line], tokensOfEntry[entry.Id]));

      var open = new List<int>();
      for (var i = 0; i < lines.Count; i++)
      {
         if (lines[i].Kind == StatementLine.Payment) result[i] = new LineMatch(i, LineMatch.Ignored);
         else open.Add(i);
      }

      // 1. Same amount, clearly the same description: best pairs first.
      var pairs = (from line in open
                   from entry in entries
                   where SameAmount(lines[line], entry)
                   let score = Score(line, entry)
                   where score >= SameThing
                   orderby score descending, line, entry.Id
                   select (line, entry, score)).ToList();
      foreach (var (line, entry, score) in pairs)
      {
         if (result[line] is not null || !free.Remove(entry.Id)) continue;
         result[line] = new LineMatch(line, LineMatch.Matched, entry.Id, score);
      }
      foreach (var line in open.Where(x => result[x] is null && elsewhere?.Invoke(x) == true)) result[line] = new LineMatch(line, LineMatch.Elsewhere);

      // 2. Same amount, descriptions that say nothing: with as many lines as entries (or more) any pairing gives
      //    the same ledger; with more entries than lines somebody has to choose.
      foreach (var group in open.Where(x => result[x] is null).GroupBy(x => (TypeOf(lines[x]), Math.Abs(lines[x].Amount))))
      {
         var candidates = free.Values.Where(x => x.Type == group.Key.Item1 && x.Value == group.Key.Item2).OrderBy(x => x.Id).ToList();
         if (candidates.Count == 0) continue;
         var waiting = group.ToList();
         if (candidates.Count > waiting.Count)
         {
            foreach (var line in waiting)
               result[line] = new LineMatch(line, LineMatch.Ambiguous, Candidates: [.. candidates.Select(x => (x.Id, Score(line, x)))]);
            foreach (var candidate in candidates) free.Remove(candidate.Id);
            continue;
         }
         for (var i = 0; i < candidates.Count; i++)
         {
            result[waiting[i]] = new LineMatch(waiting[i], LineMatch.Matched, candidates[i].Id, Score(waiting[i], candidates[i]));
            free.Remove(candidates[i].Id);
         }
      }

      // 3. Another amount, unmistakably the same description: the bill that was estimated and came different.
      var revalued = (from line in open
                      where result[line] is null
                      from entry in free.Values
                      where entry.Type == TypeOf(lines[line])
                      let score = Score(line, entry)
                      where score >= SameThingOtherAmount
                      orderby score descending, Math.Abs(entry.Value - Math.Abs(lines[line].Amount)), line, entry.Id
                      select (line, entry, score)).ToList();
      foreach (var (line, entry, score) in revalued)
      {
         if (result[line] is not null || !free.Remove(entry.Id)) continue;
         result[line] = new LineMatch(line, LineMatch.Matched, entry.Id, score, ValueDiffers: true);
      }

      foreach (var line in open) result[line] ??= new LineMatch(line, LineMatch.New);
      return result!;
   }

   public static EntryType TypeOf(StatementLine line) => line.Amount < 0 ? EntryType.Income : EntryType.Expense;

   private static bool SameAmount(StatementLine line, LedgerCandidate entry) => entry.Type == TypeOf(line) && entry.Value == Math.Abs(line.Amount);
}
