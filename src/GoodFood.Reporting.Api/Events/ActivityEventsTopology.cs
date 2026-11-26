using RabbitMQ.Client;

namespace GoodFood.Reporting.Api.Events;

/// <summary>
/// Topologie RabbitMQ du Reporting, déclarée au démarrage (sans effet si elle existe) :
/// <code>
/// goodfood.events (topic) ── order.*, payment.*, delivery.status_changed ──▶ reporting.activity-events (quorum)
///                                                                               │ message refusé
///                                                                               ▼
///               reporting.activity-events.dead-letter (fanout) ──▶ reporting.activity-events.dead-letter (quorum)
/// </code>
/// </summary>
internal static class ActivityEventsTopology
{
    public static string DeadLetterName(EventBusOptions options) => $"{options.Queue}.dead-letter";

    public static async Task DeclareAsync(IChannel channel, EventBusOptions options, CancellationToken cancellationToken)
    {
        var deadLetter = DeadLetterName(options);

        await channel.ExchangeDeclareAsync(
            options.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            deadLetter, ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            deadLetter,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(deadLetter, deadLetter, routingKey: string.Empty, cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            options.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = deadLetter,
            },
            cancellationToken: cancellationToken);
        foreach (var routingKey in ActivityEventParser.ConsumedTypes)
        {
            await channel.QueueBindAsync(options.Queue, options.Exchange, routingKey, cancellationToken: cancellationToken);
        }
    }
}
