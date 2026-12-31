using CashFlow.Application.Abstractions;
using CashFlow.Application.Recurrences;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Api.Hosting;

internal sealed class OpenSeriesScheduler(IServiceScopeFactory scopes, ILogger<OpenSeriesScheduler> logger) : DailyService
{
   protected override async Task RunAsync(CancellationToken ct)
   {
      try
      {
         foreach (var workspace in await WorkspacesWithOpenSeriesAsync(ct))
         {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<CurrentUser>().ActAsSystem(workspace);
            var created = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new ExtendOpenSeriesCommand(), ct);
            if (created > 0) logger.LogInformation("Scheduled {Count} entries of open-ended series", created);
         }
      }
      catch (Exception exception) when (exception is not OperationCanceledException)
      {
         logger.LogError(exception, "Could not extend the open-ended series");
      }
   }

   private async Task<List<string>> WorkspacesWithOpenSeriesAsync(CancellationToken ct)
   {
      await using var scope = scopes.CreateAsyncScope();
      var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
      return await db.Recurrencies.IgnoreQueryFilters()
         .Where(x => x.Count == 0 && x.RowStatus == (short)RowStatus.Active)
         .Select(x => x.ResourceID).Distinct()
         .ToListAsync(ct);
   }
}
