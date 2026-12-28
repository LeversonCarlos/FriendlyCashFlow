using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>Removes many entries at once, atomically. Selecting one leg of a transfer removes the transfer.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record BulkDeleteEntriesCommand(IReadOnlyList<long> Ids) : ICommand<BulkResult>;

internal sealed class BulkDeleteEntriesValidator : IValidator<BulkDeleteEntriesCommand>
{
   public void Validate(BulkDeleteEntriesCommand request, ValidationErrors errors)
   {
      if (request.Ids is null || request.Ids.Count == 0) errors.Add("ids", "Selecione ao menos um lançamento.");
      else if (request.Ids.Count > BulkUpdateEntriesCommand.MaxEntries)
         errors.Add("ids", "Selecione no máximo {0} lançamentos por vez.", BulkUpdateEntriesCommand.MaxEntries);
   }
}

internal sealed class BulkDeleteEntriesHandler(IAppDbContext db, AuditTrail audit) : IRequestHandler<BulkDeleteEntriesCommand, BulkResult>
{
   public async Task<BulkResult> Handle(BulkDeleteEntriesCommand request, CancellationToken ct)
   {
      var ids = request.Ids.Distinct().ToArray();
      var selected = await db.Entries.LoadByIdsAsync(ids, ct);
      var doomed = selected.ToDictionary(x => x.EntryID);

      var transferIds = selected.Where(x => x.IsTransfer).Select(x => x.TransferID!).Distinct().ToArray();
      foreach (var chunk in transferIds.Chunk(1000))
         foreach (var leg in await db.Entries.Where(x => x.TransferID != null && chunk.Contains(x.TransferID)).ToListAsync(ct))
            doomed.TryAdd(leg.EntryID, leg);

      db.Entries.RemoveRange(doomed.Values);
      audit.Record("entry.bulk-delete", null, Loc.T("{0} lançamentos excluídos em massa", doomed.Count));

      var notFound = ids.Length - selected.Count;
      IReadOnlyList<string> warnings = notFound > 0 ? [Loc.T("{0} lançamentos não foram encontrados.", notFound)] : [];
      return new BulkResult(ids.Length, selected.Count, notFound, warnings);
   }
}
