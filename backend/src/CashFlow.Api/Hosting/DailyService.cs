namespace CashFlow.Api.Hosting;

internal abstract class DailyService : BackgroundService
{
   private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);
   private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

   protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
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
         // Shutting down.
      }
   }

   protected abstract Task RunAsync(CancellationToken ct);
}
