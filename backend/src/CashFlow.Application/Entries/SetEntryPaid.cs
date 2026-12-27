using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>Marks an entry as paid/received, or back to pending.</summary>
/// <param name="PayDate">When it was paid; today when omitted.</param>
[RequireRole(WorkspaceRole.Editor)]
public sealed record SetEntryPaidCommand(long Id, bool Paid, DateOnly? PayDate = null) : ICommand<EntryDto>;

internal sealed class SetEntryPaidHandler(IAppDbContext db, EntryMapper mapper, AuditTrail audit, DateConvention dates)
   : IRequestHandler<SetEntryPaidCommand, EntryDto>
{
   public async Task<EntryDto> Handle(SetEntryPaidCommand request, CancellationToken ct)
   {
      var entry = await db.Entries.FirstOrDefaultAsync(x => x.EntryID == request.Id, ct) ?? throw Errors.NotFound("Lançamento");
      if (request.Paid) entry.Pay(dates.ToStored(request.PayDate ?? dates.Today));
      else entry.Unpay();

      audit.Record(request.Paid ? "entry.pay" : "entry.unpay", entry.EntryID, EntryDescriptions.Describe(entry));
      return await mapper.MapAsync(entry, ct);
   }
}
