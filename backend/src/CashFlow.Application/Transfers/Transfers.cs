using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Transfers;

public sealed record TransferInput(long FromAccountId, long ToAccountId, decimal Value, DateOnly Date);

public sealed record TransferDto(
   string Id, long FromAccountId, string FromAccountText, long ToAccountId, string ToAccountText,
   decimal Value, DateOnly Date, long ExpenseEntryId, long IncomeEntryId);

public sealed record GetTransferQuery(string Id) : IQuery<TransferDto>;

/// <summary>Moves money between two accounts of the workspace: an expense on one, an income on the other.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record CreateTransferCommand(TransferInput Transfer) : ICommand<TransferDto>;

[RequireRole(WorkspaceRole.Editor)]
public sealed record UpdateTransferCommand(string Id, TransferInput Transfer) : ICommand<TransferDto>;

[RequireRole(WorkspaceRole.Editor)]
public sealed record DeleteTransferCommand(string Id) : ICommand<Unit>;

internal sealed class GetTransferHandler(TransferLegs legs) : IRequestHandler<GetTransferQuery, TransferDto>
{
   public async Task<TransferDto> Handle(GetTransferQuery request, CancellationToken ct)
   {
      var (expense, income) = await legs.FindAsync(request.Id, ct);
      return await legs.DescribeAsync(expense, income, ct);
   }
}

internal sealed class CreateTransferHandler(TransferLegs legs, AuditTrail audit) : IRequestHandler<CreateTransferCommand, TransferDto>
{
   public async Task<TransferDto> Handle(CreateTransferCommand request, CancellationToken ct)
   {
      var (expense, income, from, to) = await legs.OpenAsync(request.Transfer, ct);
      audit.Record("transfer.create", expense.TransferID, $"{from.Text} → {to.Text} · {Loc.Money(expense.EntryValue)}");
      return await legs.DescribeAsync(expense, income, ct);
   }
}

internal sealed class UpdateTransferHandler(TransferLegs legs, AuditTrail audit, DateConvention dates)
   : IRequestHandler<UpdateTransferCommand, TransferDto>
{
   public async Task<TransferDto> Handle(UpdateTransferCommand request, CancellationToken ct)
   {
      var input = request.Transfer;
      var (expense, income) = await legs.FindAsync(request.Id, ct);
      var (from, to) = await legs.AccountsAsync(input, ct);
      // A transfer stays editable between the accounts it has; a leg does not move to an account out of use.
      if (expense.AccountID != from.AccountID) from.InUse("fromAccountId");
      if (income.AccountID != to.AccountID) to.InUse("toAccountId");
      var date = dates.ToStored(input.Date);

      expense.MoveToAccount(from.AccountID);
      expense.RenameLeg(TransferLegs.OutgoingText(to));
      income.MoveToAccount(to.AccountID);
      income.RenameLeg(TransferLegs.IncomingText(from));
      foreach (var leg in new[] { expense, income })
      {
         leg.ChangeValue(input.Value);
         leg.Reschedule(date);
      }

      audit.Record("transfer.update", request.Id, $"{from.Text} → {to.Text} · {Loc.Money(expense.EntryValue)}");
      return await legs.DescribeAsync(expense, income, ct);
   }
}

internal sealed class DeleteTransferHandler(IAppDbContext db, TransferLegs legs, AuditTrail audit) : IRequestHandler<DeleteTransferCommand, Unit>
{
   public async Task<Unit> Handle(DeleteTransferCommand request, CancellationToken ct)
   {
      var (expense, income) = await legs.FindAsync(request.Id, ct);
      db.Entries.RemoveRange(expense, income);
      audit.Record("transfer.delete", request.Id, $"{expense.Text} · {Loc.Money(expense.EntryValue)}");
      return Unit.Value;
   }
}

/// <summary>What the transfer use cases share: finding the two legs and wording them.</summary>
public sealed class TransferLegs(IAppDbContext db, Lookups lookups, ICurrentUser user, DateConvention dates)
{
   // Stored texts follow the previous versions, which write them in Portuguese.
   public static string OutgoingText(Account destination) => $"Transferência para {destination.Text}";
   public static string IncomingText(Account origin) => $"Transferência de {origin.Text}";

   /// <summary>Records the two legs of a new transfer.</summary>
   public async Task<(Entry Expense, Entry Income, Account From, Account To)> OpenAsync(TransferInput input, CancellationToken ct)
   {
      var (from, to) = await AccountsAsync(input, ct);
      from.InUse("fromAccountId");
      to.InUse("toAccountId");
      var transferId = Guid.NewGuid().ToString("N");
      var date = dates.ToStored(input.Date);

      var expense = Entry.TransferLeg(user.ResourceId, EntryType.Expense, transferId, OutgoingText(to), input.Value, date, from.AccountID);
      var income = Entry.TransferLeg(user.ResourceId, EntryType.Income, transferId, IncomingText(from), input.Value, date, to.AccountID);
      db.Entries.AddRange(expense, income);
      await db.SaveChangesAsync(ct);
      return (expense, income, from, to);
   }

   public async Task<(Entry Expense, Entry Income)> FindAsync(string transferId, CancellationToken ct)
   {
      var legs = string.IsNullOrWhiteSpace(transferId)
         ? []
         : await db.Entries.Where(x => x.TransferID == transferId).ToListAsync(ct);
      var expense = legs.FirstOrDefault(x => x.Kind == EntryType.Expense);
      var income = legs.FirstOrDefault(x => x.Kind == EntryType.Income);
      if (expense is null || income is null) throw Errors.NotFound("Transferência");
      return (expense, income);
   }

   public async Task<(Account From, Account To)> AccountsAsync(TransferInput input, CancellationToken ct)
   {
      if (input.FromAccountId == input.ToAccountId)
         throw Errors.Validation("toAccountId", "Escolha contas diferentes para origem e destino.");
      var from = await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == input.FromAccountId, ct)
         ?? throw Errors.Validation("fromAccountId", "Conta não encontrada.");
      var to = await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == input.ToAccountId, ct)
         ?? throw Errors.Validation("toAccountId", "Conta não encontrada.");
      return (from, to);
   }

   public async Task<TransferDto> DescribeAsync(Entry expense, Entry income, CancellationToken ct)
   {
      var accounts = await lookups.AccountsAsync(ct);
      string Name(long? id) => id.HasValue && accounts.TryGetValue(id.Value, out var account) ? account.Text : string.Empty;
      return new TransferDto(
         expense.TransferID!, expense.AccountID ?? 0, Name(expense.AccountID), income.AccountID ?? 0, Name(income.AccountID),
         expense.EntryValue, DateConvention.ToDate(expense.DueDate), expense.EntryID, income.EntryID);
   }
}
