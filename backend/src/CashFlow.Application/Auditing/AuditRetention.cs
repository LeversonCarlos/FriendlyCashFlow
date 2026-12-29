using CashFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Auditing;

public sealed class AuditOptions
{
   public const string Section = "Audit";

   /// <summary>
   /// For how many months the trail keeps how each record was before and after a command, which is
   /// what an undo needs and nearly all the trail weighs. 0 keeps it forever.
   /// </summary>
   public int RetentionMonths { get; set; } = 12;
}

/// <summary>
/// Until when what was done can be undone. Who did what and when stays for good; how each record
/// was before and after is let go once the command is older than the retention of the installation.
/// </summary>
public sealed class AuditRetention(IOptions<AuditOptions> options, TimeProvider clock)
{
   /// <summary>Commands from before this instant can no longer be undone. The beginning of time while everything is kept.</summary>
   public DateTime Since => options.Value.RetentionMonths > 0
      ? clock.GetUtcNow().UtcDateTime.AddMonths(-options.Value.RetentionMonths)
      : DateTime.MinValue;

   public bool Holds(DateTime at) => at >= Since;

   /// <summary>Removes, in every workspace, the before and after of the commands past the retention.</summary>
   /// <returns>How many changes were let go.</returns>
   public async Task<int> LetGoAsync(IAppDbContext db, CancellationToken ct = default)
   {
      var since = Since;
      if (since == DateTime.MinValue) return 0;
      return await db.AuditChanges.IgnoreQueryFilters()
         .Where(change => db.AuditLogs.Any(log => log.AuditLogID == change.AuditLogID && log.At < since))
         .ExecuteDeleteAsync(ct);
   }
}
