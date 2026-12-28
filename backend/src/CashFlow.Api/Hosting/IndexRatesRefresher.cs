using CashFlow.Application.Insights;

namespace CashFlow.Api.Hosting;

/// <summary>
/// Keeps the public economic indices (inflation, reference rate) of the currencies in use up to date: shortly after the start and then
/// a few times a day. The updater itself refuses to go to the source more than once a day, and a failure
/// only means the reports come without the corrected amounts.
/// </summary>
internal sealed class IndexRatesRefresher(IndexRateUpdater updater) : BackgroundService
{
   private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(45);
   private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

   protected override async Task ExecuteAsync(CancellationToken stoppingToken)
   {
      try
      {
         await Task.Delay(StartupDelay, stoppingToken);
         using var timer = new PeriodicTimer(Interval);
         do
         {
            await updater.EnsureInUseAsync(stoppingToken);
         } while (await timer.WaitForNextTickAsync(stoppingToken));
      }
      catch (OperationCanceledException)
      {
         // The host is shutting down.
      }
   }
}
