using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

[RequireRole(WorkspaceRole.Editor)]
public sealed record SetEntryPaidCommand(long Id, bool Paid, DateOnly? PayDate = null) : ICommand<EntryDto>;

internal sealed class SetEntryPaidHandler(IAppDbContext db, EntryMapper mapper, AuditTrail audit, DateConvention dates)
   : IRequestHandler<SetEntryPaidCommand, EntryDto>
{
   public async Task<EntryDto> Handle(SetEntryPaidCommand request, CancellationToken ct)
   {
      var entry = await db.Entries.FirstOrDefaultAsync(x => x.EntryID == request.Id, ct) ?? throw Errors.NotFound("Lançamento");
      if (!request.Paid) entry.Unpay();
      else if (request.PayDate is { } payDate) entry.Pay(dates.ToStored(payDate));
      else entry.Pay(await OnCardAsync(entry, ct) ? entry.DueDate : dates.ToStored(dates.Today));

      audit.Record(request.Paid ? "entry.pay" : "entry.unpay", entry.EntryID, EntryDescriptions.Describe(entry));
      return await mapper.MapAsync(entry, ct);
   }

   private async Task<bool> OnCardAsync(Entry entry, CancellationToken ct) =>
      entry.AccountID is { } accountId
      && await db.Accounts.AnyAsync(x => x.AccountID == accountId && x.Type == (short)AccountType.CreditCard, ct);
}
