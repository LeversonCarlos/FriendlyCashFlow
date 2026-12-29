namespace CashFlow.Api.Hosting;

/// <summary>Something the installation does on its own once a day, the first time shortly after it comes up.</summary>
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
         // The host is shutting down.
      }
   }

   /// <summary>One run. A failure is logged here and never thrown: the next day tries again.</summary>
   protected abstract Task RunAsync(CancellationToken ct);
}
