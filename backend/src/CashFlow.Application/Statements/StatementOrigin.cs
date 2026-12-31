using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Invoices;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using CashFlow.Domain.Statements;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Statements;

/// <summary>What a card has recorded for the month of a statement.</summary>
public sealed record CardLedger(long AccountId, IReadOnlyList<LedgerCandidate> Entries);

/// <summary>The card a line of a statement is of, and the entry it is there when somebody recorded it.</summary>
/// <param name="ByDigits">Known by the digits of the card, not only by having the purchase recorded.</param>
public sealed record LineOwner(long AccountId, long? EntryId, bool ByDigits);

/// <summary>
/// Tells which invoice a statement is: the month by the due date it prints or by the days of the purchases, the card
/// by the digits printed beside them and by what each card has recorded. Pure: nothing here touches the database.
/// </summary>
public static class StatementOrigin
{
   /// <summary>A purchase near the closing day may fall on either side of it: shops post late, and the day may be a guess.</summary>
   private const int DaysAroundClosing = 5;

   /// <summary>Two cards may have a purchase of the same shop and amount by chance; not this many.</summary>
   private const int Convincing = 3;

   /// <summary>The same, among the purchases made with one plastic: most of them being of a card says more.</summary>
   private const int ConvincingForPlastic = 2;

   /// <summary>Under this many entries, how many of them the statement has says nothing.</summary>
   private const int EnoughToCompare = 3;

   /// <param name="printedDueDate">The due date the statement prints, when it does.</param>
   /// <returns>The month the statement is of, when it is not the one asked for.</returns>
   public static (int Year, int Month)? OtherMonth(
      IReadOnlyList<StatementLine> lines, DateOnly? printedDueDate, int year, int month, short dueDay, short? closingDay)
   {
      InvoiceCycle Cycle(DateOnly first) => InvoiceCycle.Of(first.Year, first.Month, dueDay, closingDay);
      var asked = new DateOnly(year, month, 1);

      if (printedDueDate is { } printed)
      {
         // The bank may move the date by a few days; the invoice is the one due closest to it.
         var first = new DateOnly(printed.Year, printed.Month, 1);
         var nearest = new[] { first, first.AddMonths(-1), first.AddMonths(1) }.MinBy(x => Math.Abs(Cycle(x).DueDate.DayNumber - printed.DayNumber));
         return nearest == asked ? null : (nearest.Year, nearest.Month);
      }

      // An installment keeps the day of the purchase, months before.
      var days = lines.Where(x => x.Kind != StatementLine.Payment && x.Installment is null).Select(x => x.Date).ToList();
      var from = Cycle(asked.AddMonths(-1)).ClosingDate.AddDays(-DaysAroundClosing);
      var until = Cycle(asked).ClosingDate.AddDays(DaysAroundClosing);
      if (days.Count(x => x > from && x <= until) * 2 >= days.Count) return null;

      var most = days.GroupBy(InvoiceOf).MaxBy(x => x.Count())!;
      return most.Count() * 2 > days.Count && most.Key != asked ? (most.Key.Year, most.Key.Month) : null;

      DateOnly InvoiceOf(DateOnly day)
      {
         var first = new DateOnly(day.Year, day.Month, 1);
         while (Cycle(first).ClosingDate < day) first = first.AddMonths(1);
         return first;
      }
   }

   /// <summary>
   /// The lines that are of each card. One made with a plastic whose digits are known is of its card and of no other;
   /// the rest are of the cards that have them recorded, with the same amount and clearly the same description.
   /// </summary>
   public static IReadOnlyDictionary<long, IReadOnlyDictionary<int, LineOwner>> LinesOfEach(
      IReadOnlyList<StatementLine> lines, IReadOnlyList<CardLedger> cards, IReadOnlyDictionary<string, long> endings,
      Func<StatementLine, string, decimal?>? likeness = null)
   {
      var recorded = cards.ToDictionary(x => x.AccountId, x => StatementMatcher.Match(lines, x.Entries, likeness)
         .Where(match => match is { Status: LineMatch.Matched, ValueDiffers: false } && match.Similarity >= StatementMatcher.SameThing)
         .ToDictionary(match => match.Index, match => match.EntryId));
      var known = Known();

      return cards.ToDictionary(x => x.AccountId, x => (IReadOnlyDictionary<int, LineOwner>)Enumerable.Range(0, lines.Count)
         .Where(line => lines[line].Kind != StatementLine.Payment
            && (known.TryGetValue(lines[line].Card ?? string.Empty, out var owner) ? owner == x.AccountId : recorded[x.AccountId].ContainsKey(line)))
         .ToDictionary(line => line, line => new LineOwner(x.AccountId, recorded[x.AccountId].GetValueOrDefault(line), known.ContainsKey(lines[line].Card ?? string.Empty))));

      // Digits seen for the first time are of the card that has most of their purchases, when one does.
      Dictionary<string, long> Known()
      {
         var all = endings.ToDictionary();
         foreach (var plastic in Enumerable.Range(0, lines.Count).Where(x => lines[x].Card is not null && lines[x].Kind != StatementLine.Payment).GroupBy(x => lines[x].Card!))
         {
            if (all.ContainsKey(plastic.Key)) continue;
            var (accountId, count) = recorded.Select(x => (x.Key, plastic.Count(x.Value.ContainsKey))).MaxBy(x => x.Item2);
            if (count >= ConvincingForPlastic && count * 2 > plastic.Count()) all[plastic.Key] = accountId;
         }
         return all;
      }
   }

   /// <returns>The card the statement is of, when next to nothing in it is of the one asked for.</returns>
   public static long? OtherCard(int lines, long accountId, IReadOnlyDictionary<long, IReadOnlyDictionary<int, LineOwner>> owners)
   {
      var mine = owners[accountId].Count;
      if (owners[accountId].Values.Any(x => x.ByDigits)) return null;
      var (other, its) = owners.Where(x => x.Key != accountId).Select(x => (x.Key, x.Value.Count)).OrderByDescending(x => x.Count).FirstOrDefault();
      return its >= Math.Clamp(lines, 1, Convincing) && mine * 4 < its ? other : null;
   }

   /// <summary>
   /// The lines that are of another card and not of the one asked for: some banks issue one invoice for several cards,
   /// and each may be an account of its own. One or two alike are a coincidence, unless the digits say otherwise.
   /// </summary>
   public static IReadOnlyDictionary<int, LineOwner> Elsewhere(long accountId, IReadOnlyDictionary<long, IReadOnlyDictionary<int, LineOwner>> owners)
   {
      var mine = owners[accountId];
      var elsewhere = new Dictionary<int, LineOwner>();
      foreach (var its in owners.Where(x => x.Key != accountId).Select(x => x.Value.Where(line => !mine.ContainsKey(line.Key)).ToList()).OrderByDescending(x => x.Count))
         foreach (var (line, owner) in its)
            if (its.Count >= Convincing || owner.ByDigits) elsewhere.TryAdd(line, owner);
      return elsewhere;
   }

   /// <summary>The statement leaves out most of what the invoice has: another statement, or part of one.</summary>
   public static bool LeavesMostOut(int recorded, int found) => recorded >= EnoughToCompare && found * 2 < recorded;
}

/// <summary>What a statement turned out to be, against the invoice it was sent for.</summary>
/// <param name="Other">The invoice it seems to be, when it is another one.</param>
/// <param name="Elsewhere">By position, the lines that are of other cards.</param>
internal sealed record StatementReading((Account Account, int Year, int Month)? Other, IReadOnlyDictionary<int, LineOwner> Elsewhere)
{
   public static readonly StatementReading AsAsked = new(null, new Dictionary<int, LineOwner>());
}

/// <summary>Knows the cards of the workspace: which digits each one has, and what is recorded on it.</summary>
public sealed class StatementCards(IAppDbContext db, ICurrentUser user, DescriptionMemory memory)
{
   /// <summary>Reads a statement against every card in use. Accounts of other kinds have no invoice to be mistaken for.</summary>
   /// <param name="confirmed">The person said it is the invoice asked for: it is not put in doubt again.</param>
   internal async Task<StatementReading> ReadAsync(
      Account account, int year, int month, IReadOnlyList<StatementLine> lines, DateOnly? printedDueDate, bool confirmed, CancellationToken ct)
   {
      if (account.Kind != AccountType.CreditCard || account.DueDay is not { } dueDay) return StatementReading.AsAsked;

      var otherMonth = confirmed ? null : StatementOrigin.OtherMonth(lines, printedDueDate, year, month, dueDay, account.ClosingDay);
      var (actualYear, actualMonth) = otherMonth ?? (year, month);
      var (start, end) = DateConvention.Month(actualYear, actualMonth);

      var cards = await db.Accounts.AsNoTracking()
         .Where(x => x.Type == (short)AccountType.CreditCard && x.DueDay != null && (x.Active || x.AccountID == account.AccountID))
         .ToDictionaryAsync(x => x.AccountID, ct);
      var ids = cards.Keys.Order().ToList();
      var recorded = (await db.Entries.AsNoTracking().WithoutTransfers()
            .Where(x => x.AccountID != null && ids.Contains(x.AccountID.Value) && x.DueDate >= start && x.DueDate < end)
            .OrderBy(x => x.EntryID).ToListAsync(ct))
         .ToLookup(x => x.AccountID!.Value, x => new LedgerCandidate(x.EntryID, x.Kind, x.EntryValue, x.Text));
      var endings = await db.StatementCards.AsNoTracking().Where(x => ids.Contains(x.AccountID)).ToDictionaryAsync(x => x.Ending, x => x.AccountID, ct);

      var owners = StatementOrigin.LinesOfEach(lines, [.. ids.Select(x => new CardLedger(x, [.. recorded[x]]))], endings, memory.Likeness);
      var otherCard = StatementOrigin.OtherCard(lines.Count(x => x.Kind != StatementLine.Payment), account.AccountID, owners);
      if (confirmed && otherCard is { } mistaken)
      {
         // It is of this card after all, whatever was known of its digits.
         owners = owners.Where(x => x.Key != mistaken).ToDictionary();
         otherCard = null;
      }
      return new StatementReading(
         otherMonth is null && otherCard is null ? null : (cards[otherCard ?? account.AccountID], actualYear, actualMonth),
         StatementOrigin.Elsewhere(account.AccountID, owners));
   }

   /// <summary>Remembers that the purchases of these digits go to the account, for those that mostly did in this round.</summary>
   public async Task LearnAsync(long accountId, IEnumerable<(string? Ending, bool Here)> lines, CancellationToken ct)
   {
      var mine = lines.Where(x => StatementCard.IsEnding(x.Ending)).GroupBy(x => x.Ending!)
         .Where(x => x.Count(line => line.Here) * 2 > x.Count()).Select(x => x.Key).ToList();
      if (mine.Count == 0) return;
      var known = await db.StatementCards.Where(x => mine.Contains(x.Ending)).ToDictionaryAsync(x => x.Ending, ct);
      foreach (var ending in mine)
      {
         if (known.TryGetValue(ending, out var card)) card.MoveTo(accountId);
         else db.StatementCards.Add(StatementCard.Of(user.ResourceId, ending, accountId));
      }
   }
}
