using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Data;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace GoodFood.Reporting.Api.Events;

/// <summary>
/// Consomme les événements commande, paiement et livraison de l'Event Bus.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Un message n'est acquitté qu'une fois traité : un arrêt du service pendant un
/// traitement ne le perd pas, RabbitMQ le relivre.</item>
/// <item>Message invalide : refusé, il part dans la file d'erreurs (log <c>ERROR</c>).</item>
/// <item>MongoDB indisponible : nouvel essai sur place, avec une attente croissante jusqu'à
/// 30 s, sans perdre le message.</item>
/// <item>RabbitMQ indisponible au démarrage : nouvel essai de connexion ; une coupure ensuite
/// est rattrapée par la reconnexion automatique du client.</item>
/// </list>
/// </remarks>
internal sealed partial class ActivityEventsConsumer(
    IOptions<EventBusOptions> options,
    ActivityEventHandler handler,
    TimeProvider timeProvider,
    ILogger<ActivityEventsConsumer> logger) : BackgroundService
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    private readonly EventBusOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.ConsumerEnabled)
        {
            LogConsumerDisabled();
            return;
        }

        await using var connection = await ConnectAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await ActivityEventsTopology.DeclareAsync(channel, _options, stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: _options.Prefetch, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, message) => OnMessageAsync(channel, message, stoppingToken);
        await channel.BasicConsumeAsync(_options.Queue, autoAck: false, consumer, stoppingToken);
        LogConsuming(_options.Queue, _options.Exchange);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, timeProvider, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Arrêt du service : la fermeture du canal remet en file les messages non acquittés.
        }
    }

    private async Task<IConnection> ConnectAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(_options.Url),
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true,
            ClientProvidedName = "reporting-service",
        };

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await factory.CreateConnectionAsync(stoppingToken);
            }
            catch (BrokerUnreachableException exception)
            {
                var delay = Backoff.Delay(attempt, MaxDelay);
                LogBrokerUnreachable(exception, delay.TotalSeconds);
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
        }
    }

    private async Task OnMessageAsync(IChannel channel, BasicDeliverEventArgs message, CancellationToken stoppingToken)
    {
        EventHandlingResult result;
        try
        {
            result = await HandleWithRetryAsync(message.Body, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Arrêt pendant un traitement : message non acquitté, RabbitMQ le relivrera.
            return;
        }
        catch (Exception exception) when (!MongoErrors.IsTransient(exception))
        {
            // Erreur non passagère (bogue, document incohérent) : la retenter bloquerait la
            // file. Le message part dans la file d'erreurs pour être examiné.
            LogUnexpectedError(exception);
            result = new EventHandlingResult(EventOutcome.Rejected, null, null, $"Erreur inattendue : {exception.GetType().Name}");
        }

        switch (result.Outcome)
        {
            case EventOutcome.Processed:
                await channel.BasicAckAsync(message.DeliveryTag, multiple: false, CancellationToken.None);
                LogProcessed(result.EventId, result.Type);
                break;
            case EventOutcome.Duplicate:
                await channel.BasicAckAsync(message.DeliveryTag, multiple: false, CancellationToken.None);
                LogDuplicate(result.EventId, result.Type);
                break;
            default:
                await channel.BasicRejectAsync(message.DeliveryTag, requeue: false, CancellationToken.None);
                LogRejected(result.EventId, result.Type, result.Reason);
                break;
        }
    }

    private async Task<EventHandlingResult> HandleWithRetryAsync(ReadOnlyMemory<byte> body, CancellationToken stoppingToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await handler.HandleAsync(body, stoppingToken);
            }
            catch (Exception exception) when (MongoErrors.IsTransient(exception) && !stoppingToken.IsCancellationRequested)
            {
                var delay = Backoff.Delay(attempt, MaxDelay);
                LogDatabaseUnavailable(exception, delay.TotalSeconds);
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Consommation des événements désactivée (EventBus:ConsumerEnabled)")]
    private partial void LogConsumerDisabled();

    [LoggerMessage(Level = LogLevel.Information, Message = "Consommation de la file {Queue} (exchange {Exchange})")]
    private partial void LogConsuming(string queue, string exchange);

    [LoggerMessage(Level = LogLevel.Warning, Message = "RabbitMQ injoignable, nouvel essai dans {DelaySeconds} s")]
    private partial void LogBrokerUnreachable(Exception exception, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "MongoDB indisponible, nouvel essai du traitement dans {DelaySeconds} s")]
    private partial void LogDatabaseUnavailable(Exception exception, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "Erreur inattendue pendant le traitement d'un événement")]
    private partial void LogUnexpectedError(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Événement {EventId} ({EventType}) traité")]
    private partial void LogProcessed(string? eventId, string? eventType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Événement {EventId} ({EventType}) déjà traité, ignoré")]
    private partial void LogDuplicate(string? eventId, string? eventType);

    [LoggerMessage(Level = LogLevel.Error, Message = "Événement {EventId} ({EventType}) refusé, envoyé dans la file d'erreurs : {Reason}")]
    private partial void LogRejected(string? eventId, string? eventType, string? reason);
}
