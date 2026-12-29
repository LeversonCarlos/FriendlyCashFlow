using CashFlow.Application.Abstractions;
using CashFlow.Application.Recurrences;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Api.Hosting;

/// <summary>
/// Once a day, keeps the open-ended series (rent, subscriptions) of every workspace scheduled three months ahead,
/// so forecasts always see the bills that are known to come.
/// </summary>
internal sealed class OpenSeriesScheduler(IServiceScopeFactory scopes, ILogger<OpenSeriesScheduler> logger) : BackgroundService
{
   private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);
   private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

   protected override async Task ExecuteAsync(CancellationToken stoppingToken)
   {
      try
      {
         await Task.Delay(StartupDelay, stoppingToken);
         using var timer = new PeriodicTimer(Interval);
         do
         {
            await RunAsync(stoppingToken);
         } while (await timer.WaitForNextTickAsync(stoppingToken));
      }
      catch (OperationCanceledException)
      {
         // The host is shutting down.
      }
   }

   private async Task RunAsync(CancellationToken ct)
   {
      try
      {
         foreach (var workspace in await WorkspacesWithOpenSeriesAsync(ct))
         {
            // Each workspace gets its own scope, and therefore its own tenant and transaction.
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
