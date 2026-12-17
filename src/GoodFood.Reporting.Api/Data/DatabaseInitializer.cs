using GoodFood.Reporting.Api.Common;

namespace GoodFood.Reporting.Api.Data;

/// <summary>
/// Crée les index au démarrage, en réessayant tant que la base est injoignable (le service
/// démarre même si MongoDB n'est pas encore prêt).
/// </summary>
internal sealed partial class DatabaseInitializer(
    ReportingDatabase database,
    TimeProvider timeProvider,
    ILogger<DatabaseInitializer> logger) : BackgroundService
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var attempt = 1; !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await database.EnsureIndexesAsync(stoppingToken);
                LogIndexesReady();
                return;
            }
            catch (Exception exception) when (MongoErrors.IsTransient(exception))
            {
                var delay = Backoff.Delay(attempt, MaxDelay);
                LogDatabaseUnavailable(exception, delay.TotalSeconds);
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Index MongoDB prêts")]
    private partial void LogIndexesReady();

    [LoggerMessage(Level = LogLevel.Warning, Message = "MongoDB indisponible pour créer les index, nouvel essai dans {DelaySeconds} s")]
    private partial void LogDatabaseUnavailable(Exception exception, double delaySeconds);
}
