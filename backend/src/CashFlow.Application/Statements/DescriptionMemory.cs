using CashFlow.Application.Abstractions;
using CashFlow.Domain;
using CashFlow.Domain.Statements;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Statements;

/// <summary>
/// What the workspace knows about the descriptions of statements: the rules people wrote, what was learned
/// from previous statements and the patterns book. Proposes a description and a category for a statement
/// line, and learns from the answers.
/// </summary>
public sealed class DescriptionMemory(IAppDbContext db, ICurrentUser user)
{
   public const string Rule = "rule";
   public const string Alias = "alias";
   public const string Pattern = "pattern";
   public const string None = "none";

   /// <summary>A pattern must look at least this much like the line to be proposed.</summary>
   private const decimal Recognisable = 0.5m;

   /// <summary>Recorded with this name before, at other amounts or days: enough for an equal amount, not to change one.</summary>
   private const decimal KnownOtherwise = 0.5m;

   private Dictionary<(short Type, string Key), List<StatementAlias>> _learned = [];
   private Dictionary<(short Type, string Key), List<StatementRule>> _written = [];
   private readonly Dictionary<(short Type, string Key), IReadOnlyList<DescriptionRule>> _rules = [];
   private List<(short Type, string Text, long CategoryId, int Uses, string[] Tokens)> _patterns = [];
   private HashSet<long> _categories = [];
   private bool _loaded;

   public sealed record Suggestion(string Text, long? CategoryId, decimal Confidence, string Source);

   public async Task LoadAsync(CancellationToken ct)
   {
      if (_loaded) return;
      _categories = [.. await db.Categories.Select(x => x.CategoryID).ToListAsync(ct)];
      _learned = (await db.StatementAliases.ToListAsync(ct)).GroupBy(x => (x.Type, x.Key)).ToDictionary(g => g.Key, g => g.ToList());
      _written = (await db.StatementRules.ToListAsync(ct)).GroupBy(x => (x.Type, x.Key)).ToDictionary(g => g.Key, g => g.ToList());
      _patterns = [.. (await db.Patterns.AsNoTracking().Select(x => new { x.Type, x.Text, x.CategoryID, x.Count }).ToListAsync(ct))
         .Where(x => _categories.Contains(x.CategoryID))
         .Select(x => (x.Type, x.Text, x.CategoryID, (int)x.Count, StatementText.Tokens(x.Text)))];
      _loaded = true;
   }

   public static string KeyOf(string? description)
   {
      var key = StatementText.Key(description);
      return key.Length > StatementAlias.KeyMaxLength ? key[..StatementAlias.KeyMaxLength] : key;
   }

   /// <summary>The rules that answer for a description: the ones written for it, or the ones that follow from what was learned.</summary>
   public IReadOnlyList<DescriptionRule> RulesOf(EntryType type, string description)
   {
      var key = ((short)type, KeyOf(description));
      if (key.Item2.Length == 0) return [];
      if (_rules.TryGetValue(key, out var known)) return known;
      return _rules[key] = _written.TryGetValue(key, out var written)
         ? [.. written.Select(x => new DescriptionRule(x.MinValue, x.MaxValue, x.Days, x.Text, Live(x.CategoryID))).OrderBy(x => x.MinValue ?? 0).ThenBy(x => x.MaxValue ?? decimal.MaxValue)]
         : DescriptionRules.From([.. _learned.GetValueOrDefault(key, [])
            .Select(x => new KnownAnswer(x.Text, Live(x.CategoryID), x.Uses, x.UpdatedAt, x.LowestValue, x.HighestValue, x.Days))]);
   }

   public DescriptionRule? AnswerTo(StatementLine line) =>
      RulesOf(StatementMatcher.TypeOf(line), line.Description).FirstOrDefault(x => x.Covers(Math.Abs(line.Amount), line.Date));

   /// <summary>How much an entry with this text looks like the line, going by what is known: null when that says nothing.</summary>
   public decimal? Likeness(StatementLine line, string text)
   {
      if (AnswerTo(line) is { } answer && Same(answer.Text, text)) return 1m;
      return Learned(line, text) is not null || RulesOf(StatementMatcher.TypeOf(line), line.Description).Any(x => Same(x.Text, text)) ? KnownOtherwise : null;
   }

   /// <summary>
   /// The name an entry already recorded should have instead, when there is one. A rule somebody wrote has the
   /// last word over an entry still open; what was only learned does not argue with a name the same description
   /// had before at such an amount. A settled entry keeps the name it was given, and so does one that says more.
   /// </summary>
   public DescriptionRule? BetterFor(StatementLine line, string text, bool settled)
   {
      if (AnswerTo(line) is not { } answer || Same(answer.Text, text)) return null;
      var key = KeyOf(line.Description);
      if (KeyOf(text) == key) return answer;
      if (text.Trim().StartsWith(answer.Text.Trim() + ' ', StringComparison.OrdinalIgnoreCase)) return null;

      var written = _written.ContainsKey(((short)StatementMatcher.TypeOf(line), key));
      var known = Learned(line, text);
      if (settled) return written && known is null ? answer : null;
      if (written || known is null) return answer;
      var value = Math.Abs(line.Amount);
      return known.LowestValue is null || (value >= known.LowestValue && value <= known.HighestValue) ? null : answer;
   }

   /// <summary>The category that goes with this text, for an entry that was left without one.</summary>
   public long? CategoryOf(StatementLine line, string text)
   {
      if (AnswerTo(line) is { } answer && Same(answer.Text, text)) return answer.CategoryId;
      if (Learned(line, text) is { } known) return Live(known.CategoryID);
      var type = (short)StatementMatcher.TypeOf(line);
      return _patterns.Where(x => x.Type == type && Same(x.Text, text)).OrderByDescending(x => x.Uses).Select(x => (long?)x.CategoryId).FirstOrDefault();
   }

   public Suggestion Suggest(StatementLine line)
   {
      var type = (short)StatementMatcher.TypeOf(line);
      if (AnswerTo(line) is { } answer)
         return new Suggestion(answer.Text, answer.CategoryId, 1m, _written.ContainsKey((type, KeyOf(line.Description))) ? Rule : Alias);

      var tokens = StatementText.Tokens(line.Description);
      var best = _patterns.Where(x => x.Type == type)
         .Select(x => (Pattern: x, Score: StatementText.Similarity(tokens, x.Tokens)))
         .Where(x => x.Score >= Recognisable)
         .OrderByDescending(x => x.Score).ThenByDescending(x => x.Pattern.Uses)
         .FirstOrDefault();
      return best.Pattern.Text is null
         ? new Suggestion(line.Description.Trim(), null, 0m, None)
         : new Suggestion(best.Pattern.Text, best.Pattern.CategoryId, best.Score, Pattern);
   }

   /// <summary>Remembers how a statement description ended up recorded, at which amount and on which day.</summary>
   public void Learn(EntryType type, string? statementText, string text, long? categoryId, decimal value, DateOnly? date)
   {
      var key = ((short)type, KeyOf(statementText));
      // The statement text itself, without a category, says nothing the next statement will not say.
      if (key.Item2.Length == 0 || (categoryId is null && KeyOf(text) == key.Item2)) return;

      if (!_learned.TryGetValue(key, out var known)) _learned[key] = known = [];
      var alias = known.Find(x => Same(x.Text, text));
      if (alias is null)
      {
         alias = StatementAlias.Learn(user.ResourceId, key.Item2, type, text);
         db.StatementAliases.Add(alias);
         known.Add(alias);
      }
      alias.Confirm(text, categoryId, value, date);
      _rules.Remove(key);
   }

   /// <summary>Puts these rules in place of the ones the description has. With none, what was learned about it is forgotten too.</summary>
   public void Write(EntryType type, string description, IReadOnlyList<DescriptionRule> rules)
   {
      var key = ((short)type, KeyOf(description));
      if (_written.Remove(key, out var before)) db.StatementRules.RemoveRange(before);
      if (rules.Count > 0)
      {
         List<StatementRule> written = [.. rules.Select(x => StatementRule.Of(user.ResourceId, key.Item2, type, x.MinValue, x.MaxValue, x.Days, x.Text, x.CategoryId))];
         db.StatementRules.AddRange(written);
         _written[key] = written;
      }
      else if (_learned.Remove(key, out var learned)) db.StatementAliases.RemoveRange(learned);
      _rules.Remove(key);
   }

   private StatementAlias? Learned(StatementLine line, string text) =>
      _learned.GetValueOrDefault(((short)StatementMatcher.TypeOf(line), KeyOf(line.Description)))?.Find(x => Same(x.Text, text));

   private long? Live(long? categoryId) => categoryId is { } id && _categories.Contains(id) ? id : null;

   private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
