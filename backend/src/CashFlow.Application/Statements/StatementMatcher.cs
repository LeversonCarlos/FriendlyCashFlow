using CashFlow.Domain;

namespace CashFlow.Application.Statements;

public sealed record LedgerCandidate(long Id, EntryType Type, decimal Value, string Text);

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

public static class StatementMatcher
{
   public const decimal SameThing = 0.3m;

   public const decimal SameThingOtherAmount = 0.6m;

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

      // Same amount, no similar description: ambiguous only when there are more entries than lines.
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
