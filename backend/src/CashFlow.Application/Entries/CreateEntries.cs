using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// Records one or many entries atomically: either all are saved or none.
/// An entry with a recurrence also schedules the following occurrences.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record CreateEntriesCommand(IReadOnlyList<EntryInput> Entries) : ICommand<IReadOnlyList<EntryDto>>
{
   public const int MaxEntries = 1000;
}

internal sealed class CreateEntriesValidator : IValidator<CreateEntriesCommand>
{
   public void Validate(CreateEntriesCommand request, ValidationErrors errors)
   {
      if (request.Entries is null || request.Entries.Count == 0) errors.Add("entries", "Informe ao menos um lançamento.");
      else if (request.Entries.Count > CreateEntriesCommand.MaxEntries)
         errors.Add("entries", "Envie no máximo {0} lançamentos por vez.", CreateEntriesCommand.MaxEntries);
   }
}

internal sealed class CreateEntriesHandler(
   IAppDbContext db, ICurrentUser user, PatternBook patterns, EntryMapper mapper, AuditTrail audit, DateConvention dates)
   : IRequestHandler<CreateEntriesCommand, IReadOnlyList<EntryDto>>
{
   /// <summary>How many months ahead an open-ended series is kept scheduled.</summary>
   public const int OpenSeriesHorizon = 3;

   public async Task<IReadOnlyList<EntryDto>> Handle(CreateEntriesCommand request, CancellationToken ct)
   {
      var accounts = await db.Accounts.ToDictionaryAsync(x => x.AccountID, ct);
      var categories = await db.Categories.ToDictionaryAsync(x => x.CategoryID, ct);

      var heads = new List<Entry>(request.Entries.Count);
      var scheduled = 0;
      for (var i = 0; i < request.Entries.Count; i++)
      {
         var field = request.Entries.Count == 1 ? string.Empty : $"entries[{i}].";
         var input = request.Entries[i];
         if (!accounts.ContainsKey(input.AccountId)) throw Errors.Validation(field + "accountId", "Conta não encontrada.");
         Category? category = null;
         if (input.CategoryId is > 0 && !categories.TryGetValue(input.CategoryId.Value, out category))
            throw Errors.Validation(field + "categoryId", "Categoria não encontrada.");

         var series = await BuildAsync(input, category, ct);
         db.Entries.AddRange(series);
         heads.Add(series[0]);
         scheduled += series.Count;
      }

      await db.SaveChangesAsync(ct);
      if (heads.Count == 1) audit.Record("entry.create", heads[0].EntryID, EntryDescriptions.Describe(heads[0]));
      else audit.Record("entry.batch-create", null, Loc.T("{0} lançamentos criados ({1} com as repetições)", heads.Count, scheduled));
      return await mapper.MapAsync(heads, ct);
   }

   /// <summary>A series without end is born with what falls before its horizon, and at least its first occurrence.</summary>
   private int OpenOccurrences(DateTime firstDue, RecurrenceType frequency)
   {
      var horizon = dates.Today.AddMonths(OpenSeriesHorizon).ToDateTime(TimeOnly.MinValue);
      var occurrences = 1;
      while (occurrences < Recurrency.MaxOccurrences && LedgerRules.Occurrence(firstDue, frequency, occurrences) < horizon) occurrences++;
      return occurrences;
   }

   private async Task<List<Entry>> BuildAsync(EntryInput input, Category? category, CancellationToken ct)
   {
      var firstDue = dates.ToStored(input.DueDate);
      var first = Entry.Create(user.ResourceId, input.Type, input.Text, input.Value, firstDue, input.AccountId);
      var patternId = await patterns.ResolveAsync(input.Type, category, first.Text, ct);
      first.Describe(first.Text, category, patternId);
      if (input.Paid) first.Pay(dates.ToStored(input.PayDate ?? input.DueDate));
      if (input.Recurrence is not { } recurrence) return [first];

      if (patternId is null) throw Errors.Validation("categoryId", "Lançamentos recorrentes precisam de uma categoria.");
      var occurrences = recurrence.Count == 0 ? OpenOccurrences(firstDue, recurrence.Type) : recurrence.Count;
      var lastDue = LedgerRules.Occurrence(firstDue, recurrence.Type, occurrences - 1);
      var values = recurrence.SplitTotal && recurrence.Count > 0
         ? LedgerRules.SplitInstallments(first.EntryValue, occurrences)
         : [.. Enumerable.Repeat(first.EntryValue, occurrences)];

      var series = Recurrency.Start(user.ResourceId, patternId.Value, input.AccountId, values[^1], recurrence.Type, recurrence.Count, firstDue, lastDue);
      db.Recurrencies.Add(series);
      await db.SaveChangesAsync(ct); // the entries need the id of their series

      first.ChangeValue(values[0]);
      first.JoinSeries(series.RecurrencyID);
      var entries = new List<Entry>(occurrences) { first };
      for (var i = 1; i < occurrences; i++)
      {
         var next = Entry.Create(user.ResourceId, input.Type, first.Text, values[i], LedgerRules.Occurrence(firstDue, recurrence.Type, i), input.AccountId);
         next.Describe(first.Text, category, patternId);
         next.JoinSeries(series.RecurrencyID);
         entries.Add(next);
      }
      return entries;
   }
}

internal static class EntryDescriptions
{
   /// <summary>One line that identifies an entry in the audit trail.</summary>
   public static string Describe(Entry entry) => $"{entry.Text} · {Loc.Money(entry.SignedValue)} · {Loc.Date(entry.DueDate)}";
}
