using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Invoices;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using CashFlow.Domain.Statements;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Statements;

public sealed record CardLedger(long AccountId, IReadOnlyList<LedgerCandidate> Entries);

public sealed record LineOwner(long AccountId, long? EntryId, bool ByDigits);

public static class StatementOrigin
{
   /// <summary>Shops post late, so a purchase near the closing day may be on either side of it.</summary>
   private const int DaysAroundClosing = 5;

   /// <summary>Fewer than this may be a coincidence.</summary>
   private const int Convincing = 3;

   private const int ConvincingForPlastic = 2;

   private const int EnoughToCompare = 3;

   public static (int Year, int Month)? OtherMonth(
      IReadOnlyList<StatementLine> lines, DateOnly? printedDueDate, int year, int month, short dueDay, short? closingDay)
   {
      InvoiceCycle Cycle(DateOnly first) => InvoiceCycle.Of(first.Year, first.Month, dueDay, closingDay);
      var asked = new DateOnly(year, month, 1);

      if (printedDueDate is { } printed)
      {
         // Banks move the due date by a few days: the closest one wins.
         var first = new DateOnly(printed.Year, printed.Month, 1);
         var nearest = new[] { first, first.AddMonths(-1), first.AddMonths(1) }.MinBy(x => Math.Abs(Cycle(x).DueDate.DayNumber - printed.DayNumber));
         return nearest == asked ? null : (nearest.Year, nearest.Month);
      }

      // Installments keep the date of the purchase, months before.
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

   public static long? OtherCard(int lines, long accountId, IReadOnlyDictionary<long, IReadOnlyDictionary<int, LineOwner>> owners)
   {
      var mine = owners[accountId].Count;
      if (owners[accountId].Values.Any(x => x.ByDigits)) return null;
      var (other, its) = owners.Where(x => x.Key != accountId).Select(x => (x.Key, x.Value.Count)).OrderByDescending(x => x.Count).FirstOrDefault();
      return its >= Math.Clamp(lines, 1, Convincing) && mine * 4 < its ? other : null;
   }

   /// <summary>Some banks issue one invoice for several cards.</summary>
   public static IReadOnlyDictionary<int, LineOwner> Elsewhere(long accountId, IReadOnlyDictionary<long, IReadOnlyDictionary<int, LineOwner>> owners)
   {
      var mine = owners[accountId];
      var elsewhere = new Dictionary<int, LineOwner>();
      foreach (var its in owners.Where(x => x.Key != accountId).Select(x => x.Value.Where(line => !mine.ContainsKey(line.Key)).ToList()).OrderByDescending(x => x.Count))
         foreach (var (line, owner) in its)
            if (its.Count >= Convincing || owner.ByDigits) elsewhere.TryAdd(line, owner);
      return elsewhere;
   }

   public static bool LeavesMostOut(int recorded, int found) => recorded >= EnoughToCompare && found * 2 < recorded;
}

internal sealed record StatementReading((Account Account, int Year, int Month)? Other, IReadOnlyDictionary<int, LineOwner> Elsewhere)
{
   public static readonly StatementReading AsAsked = new(null, new Dictionary<int, LineOwner>());
}

public sealed class StatementCards(IAppDbContext db, ICurrentUser user, DescriptionMemory memory)
{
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
         owners = owners.Where(x => x.Key != mistaken).ToDictionary();
         otherCard = null;
      }
      return new StatementReading(
         otherMonth is null && otherCard is null ? null : (cards[otherCard ?? account.AccountID], actualYear, actualMonth),
         StatementOrigin.Elsewhere(account.AccountID, owners));
   }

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
