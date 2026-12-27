using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Accounts;

[RequireRole(WorkspaceRole.Editor)]
public sealed record DeleteAccountCommand(long Id) : ICommand<Unit>;

internal sealed class DeleteAccountHandler(IAppDbContext db, AuditTrail audit) : IRequestHandler<DeleteAccountCommand, Unit>
{
   public async Task<Unit> Handle(DeleteAccountCommand request, CancellationToken ct)
   {
      var account = await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == request.Id, ct) ?? throw Errors.NotFound("Conta");
      // An account with history is deactivated, never removed: its entries would lose their balance.
      if (await db.Entries.AnyAsync(x => x.AccountID == request.Id, ct))
         throw Errors.Conflict("Esta conta possui lançamentos. Desative-a para preservar o histórico.");

      account.Remove();
      audit.Record("account.delete", account.AccountID, account.Text);
      return Unit.Value;
   }
}
