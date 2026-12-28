using CashFlow.Application.Abstractions;
using CashFlow.Application.Auditing;
using CashFlow.Application.Ledger;

namespace CashFlow.Application.Messaging;

/// <summary>
/// One transaction that covers the work, the pending changes, the reconciliation of balances, pattern
/// counters and series numbering, and the before/after mementos of the audit trail.
/// </summary>
public sealed class UnitOfWork(IAppDbContext db, LedgerReconciler reconciler, ChangeJournal journal, AuditTrail audit)
{
   /// <param name="commit">False runs everything for real and then rolls back: a faithful dry run.</param>
   public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken ct, bool commit = true)
   {
      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      var result = await work();
      await db.SaveChangesAsync(ct);
      await reconciler.ReconcileAsync(ct);
      await audit.KeepAsync(journal.Drain(), ct);

      if (commit) await transaction.CommitAsync(ct);
      else await transaction.RollbackAsync(ct);
      return result;
   }
}
