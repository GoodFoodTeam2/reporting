using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace GoodFood.Reporting.Tests.Support;

/// <summary>Publie des messages sur l'exchange de test, comme le font la Commande et la Livraison.</summary>
internal sealed class EventBusClient : IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly string _exchange;

    private EventBusClient(IConnection connection, IChannel channel, string exchange)
    {
        _connection = connection;
        _channel = channel;
        _exchange = exchange;
    }

    public static async Task<EventBusClient> ConnectAsync(string exchange)
    {
        var factory = new ConnectionFactory { Uri = new Uri(TestEnvironment.EventBusUrl) };
        var connection = await factory.CreateConnectionAsync();
        var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
        return new EventBusClient(connection, channel, exchange);
    }

    /// <summary>Publie un message ; la clé de routage est le type de l'événement.</summary>
    public async Task PublishAsync(string routingKey, byte[] body)
    {
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            Type = routingKey,
        };
        await _channel.BasicPublishAsync(_exchange, routingKey, mandatory: true, properties, body);
    }

    /// <summary>Attend que le service ait déclaré sa file et commencé à la consommer.</summary>
    public async Task WaitForConsumerAsync(string queue)
    {
        await Eventually.TrueAsync(async () =>
        {
            try
            {
                await using var probe = await _connection.CreateChannelAsync();
                var declared = await probe.QueueDeclarePassiveAsync(queue);
                return declared.ConsumerCount > 0;
            }
            catch (OperationInterruptedException)
            {
                return false;
            }
        }, "le service ne consomme pas la file");
    }

    /// <summary>Nombre de messages en attente dans une file.</summary>
    public async Task<uint> MessageCountAsync(string queue)
    {
        await using var probe = await _connection.CreateChannelAsync();
        return await probe.MessageCountAsync(queue);
    }

    public async ValueTask DisposeAsync()
    {
        await _channel.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
