using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Accounts;

[RequireRole(WorkspaceRole.Editor)]
public sealed record CreateAccountCommand(AccountInput Account) : ICommand<AccountDto>;

[RequireRole(WorkspaceRole.Editor)]
public sealed record UpdateAccountCommand(long Id, AccountInput Account) : ICommand<AccountDto>;

internal sealed class CreateAccountHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit)
   : IRequestHandler<CreateAccountCommand, AccountDto>
{
   public async Task<AccountDto> Handle(CreateAccountCommand request, CancellationToken ct)
   {
      var input = request.Account;
      var account = Account.Open(user.ResourceId, input.Text, input.Type, input.Active, input.ClosingDay, input.DueDay);
      await AccountRules.EnsureUniqueNameAsync(db, account, ct);

      db.Accounts.Add(account);
      await db.SaveChangesAsync(ct);
      audit.Record("account.create", account.AccountID, account.Text);
      return AccountDto.From(account);
   }
}

internal sealed class UpdateAccountHandler(IAppDbContext db, AuditTrail audit, IDispatcher dispatcher)
   : IRequestHandler<UpdateAccountCommand, AccountDto>
{
   public async Task<AccountDto> Handle(UpdateAccountCommand request, CancellationToken ct)
   {
      var input = request.Account;
      var account = await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == request.Id, ct) ?? throw Errors.NotFound("Conta");
      account.Change(input.Text, input.Type, input.Active, input.ClosingDay, input.DueDay);
      await AccountRules.EnsureUniqueNameAsync(db, account, ct);

      audit.Record("account.update", account.AccountID, account.Text);
      await db.SaveChangesAsync(ct);
      return (await dispatcher.Send(new ListAccountsQuery(), ct)).First(x => x.Id == account.AccountID);
   }
}

internal static class AccountRules
{
   public static async Task EnsureUniqueNameAsync(IAppDbContext db, Account account, CancellationToken ct)
   {
      if (await db.Accounts.AnyAsync(x => x.AccountID != account.AccountID && x.Text == account.Text, ct))
         throw Errors.Conflict("Já existe uma conta com este nome.");
   }

   /// <summary>
   /// An account taken out of use takes no new entry: what it has is read, changed where it is and
   /// brought back by an import or an undo, and nothing else is written to it.
   /// </summary>
   /// <param name="field">The field of the request that named the account.</param>
   public static Account InUse(this Account? account, string field)
   {
      if (account is null) throw Errors.Validation(field, "Conta não encontrada.");
      if (!account.Active) throw Errors.Validation(field, "A conta {0} está fora de uso e não recebe lançamentos novos.", account.Text);
      return account;
   }
}
