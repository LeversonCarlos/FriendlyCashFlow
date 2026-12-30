using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// Changes an entry. With <see cref="SeriesScope.Future"/> the same description, category, account and
/// value are applied to the following unpaid occurrences of its series, re-dated from the new due date
/// when the date changed.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record UpdateEntryCommand(long Id, EntryInput Entry, SeriesScope Scope = SeriesScope.Single) : ICommand<EntryDto>;

internal sealed class UpdateEntryHandler(IAppDbContext db, PatternBook patterns, EntryMapper mapper, AuditTrail audit, DateConvention dates)
   : IRequestHandler<UpdateEntryCommand, EntryDto>
{
   public async Task<EntryDto> Handle(UpdateEntryCommand request, CancellationToken ct)
   {
      var input = request.Entry;
      var entry = await db.Entries.FirstOrDefaultAsync(x => x.EntryID == request.Id, ct) ?? throw Errors.NotFound("Lançamento");
      if (entry.IsTransfer) throw Errors.Validation("id", "Transferências são alteradas pela rota de transferências.");
      if (input.Type != entry.Kind) throw Errors.Validation("type", "O tipo de um lançamento não pode ser alterado.");

      // An entry stays editable where it is; moving it to an account out of use would be a new entry there.
      var account = await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == input.AccountId, ct);
      if (account is null || entry.AccountID != input.AccountId) account.InUse("accountId");
      Category? category = null;
      if (input.CategoryId is > 0)
         category = await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == input.CategoryId, ct)
            ?? throw Errors.Validation("categoryId", "Categoria não encontrada.");

      var previousDue = entry.DueDate;
      var patternId = await patterns.ResolveAsync(entry.Kind, category, input.Text.Trim(), ct);
      entry.Describe(input.Text, category, patternId);
      entry.ChangeValue(input.Value);
      entry.MoveToAccount(input.AccountId);
      entry.Reschedule(dates.ToStored(input.DueDate));
      if (input.Paid) entry.Pay(dates.ToStored(input.PayDate ?? input.DueDate));
      else entry.Unpay();

      var followsSeries = request.Scope == SeriesScope.Future && entry.RecurrencyID is > 0;
      if (followsSeries) await ApplyToFollowingAsync(entry, category, previousDue, ct);

      audit.Record(followsSeries ? "entry.update-series" : "entry.update", entry.EntryID, EntryDescriptions.Describe(entry));
      return await mapper.MapAsync(entry, ct);
   }

   private async Task ApplyToFollowingAsync(Entry edited, Category? category, DateTime previousDue, CancellationToken ct)
   {
      var series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == edited.RecurrencyID, ct);
      // The order is the one kept so far: the edited occurrence stands where it was, whatever day it went to.
      var schedule = await db.Entries.Where(x => x.RecurrencyID == edited.RecurrencyID).OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).ToListAsync(ct);

      foreach (var next in schedule.Skip(schedule.IndexOf(edited) + 1).Where(x => !x.Paid))
      {
         next.Describe(edited.Text, category, edited.PatternID);
         next.ChangeValue(edited.EntryValue);
         next.MoveToAccount(edited.AccountID!.Value);
      }
      if (edited.DueDate.Date != previousDue.Date) LedgerRules.Redate(schedule, edited, series?.Frequency ?? RecurrenceType.Monthly);
      series?.Retarget(edited.PatternID, edited.AccountID!.Value, edited.EntryValue);
   }
}
