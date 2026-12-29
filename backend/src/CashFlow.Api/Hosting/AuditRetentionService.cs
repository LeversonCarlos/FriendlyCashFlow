using CashFlow.Application.Abstractions;
using CashFlow.Application.Auditing;

namespace CashFlow.Api.Hosting;

/// <summary>
/// Once a day, lets go of what the audit trail kept to undo commands that are past the retention
/// of the installation, so the trail does not grow for ever.
/// </summary>
internal sealed class AuditRetentionService(IServiceScopeFactory scopes, AuditRetention retention, ILogger<AuditRetentionService> logger) : DailyService
{
   protected override async Task RunAsync(CancellationToken ct)
   {
      try
      {
         await using var scope = scopes.CreateAsyncScope();
         var gone = await retention.LetGoAsync(scope.ServiceProvider.GetRequiredService<IAppDbContext>(), ct);
         if (gone > 0) logger.LogInformation("Let go of the before and after of {Count} audited changes past the retention", gone);
      }
      catch (Exception exception) when (exception is not OperationCanceledException)
      {
         logger.LogError(exception, "Could not apply the retention of the audit trail");
      }
   }
}
