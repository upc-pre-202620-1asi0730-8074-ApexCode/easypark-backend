using EasyPark.Platform.ExtendedFeatures.Application;

namespace EasyPark.Platform.ExtendedFeatures.Infrastructure.BackgroundJobs;

/// <summary>
///     Periodically evaluates the enabled alert rules of every facility. Configuration:
///     <c>ExtendedFeatures:AlertWorkerEnabled</c> (default true) and <c>ExtendedFeatures:AlertIntervalSeconds</c>
///     (default 60, minimum 15).
/// </summary>
public class AlertEvaluationWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<AlertEvaluationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("ExtendedFeatures:AlertWorkerEnabled", true))
        {
            logger.LogInformation("Alert evaluation worker disabled by configuration");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(15,
            configuration.GetValue("ExtendedFeatures:AlertIntervalSeconds", 60)));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var service = scope.ServiceProvider.GetRequiredService<AlertEvaluationService>();
                    await service.EvaluateAllAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning(exception, "Alert evaluation run failed; it will be retried");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Application shutting down.
        }
    }
}
