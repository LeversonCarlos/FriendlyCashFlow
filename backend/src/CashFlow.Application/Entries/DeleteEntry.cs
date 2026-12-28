using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// Removes an entry. A transfer loses both legs. With <see cref="SeriesScope.Future"/> the following
/// unpaid occurrences of the series go too, and an open-ended series stops being scheduled.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record DeleteEntryCommand(long Id, SeriesScope Scope = SeriesScope.Single) : ICommand<Unit>;

internal sealed class DeleteEntryHandler(IAppDbContext db, AuditTrail audit) : IRequestHandler<DeleteEntryCommand, Unit>
{
   public async Task<Unit> Handle(DeleteEntryCommand request, CancellationToken ct)
   {
      var entry = await db.Entries.FirstOrDefaultAsync(x => x.EntryID == request.Id, ct) ?? throw Errors.NotFound("Lançamento");
      var doomed = new List<Domain.Ledger.Entry> { entry };

      if (entry.IsTransfer)
         doomed.AddRange(await db.Entries.Where(x => x.TransferID == entry.TransferID && x.EntryID != entry.EntryID).ToListAsync(ct));

      var wholeSeries = request.Scope == SeriesScope.Future && entry.RecurrencyID is > 0;
      if (wholeSeries)
      {
         doomed.AddRange(await db.Entries
            .Where(x => x.RecurrencyID == entry.RecurrencyID && !x.Paid && x.EntryID != entry.EntryID && x.DueDate > entry.DueDate)
            .ToListAsync(ct));
         var series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == entry.RecurrencyID, ct);
         var kept = await db.Entries.CountAsync(x => x.RecurrencyID == entry.RecurrencyID, ct) - doomed.Count;
         series?.Close(kept);
      }

      db.Entries.RemoveRange(doomed);
      audit.Record(wholeSeries ? "entry.delete-series" : "entry.delete", entry.EntryID, EntryDescriptions.Describe(entry));
      return Unit.Value;
   }
}
