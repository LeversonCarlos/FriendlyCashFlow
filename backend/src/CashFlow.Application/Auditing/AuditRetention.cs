using CashFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Auditing;

public sealed class AuditOptions
{
   public const string Section = "Audit";

   public int RetentionMonths { get; set; } = 12;
}

public sealed class AuditRetention(IOptions<AuditOptions> options, TimeProvider clock)
{
   public DateTime Since => options.Value.RetentionMonths > 0
      ? clock.GetUtcNow().UtcDateTime.AddMonths(-options.Value.RetentionMonths)
      : DateTime.MinValue;

   public bool Holds(DateTime at) => at >= Since;

   public async Task<int> LetGoAsync(IAppDbContext db, CancellationToken ct = default)
   {
      var since = Since;
      if (since == DateTime.MinValue) return 0;
      return await db.AuditChanges.IgnoreQueryFilters()
         .Where(change => db.AuditLogs.Any(log => log.AuditLogID == change.AuditLogID && log.At < since))
         .ExecuteDeleteAsync(ct);
   }
}
