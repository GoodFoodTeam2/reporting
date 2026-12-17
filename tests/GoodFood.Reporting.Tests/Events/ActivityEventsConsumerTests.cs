using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Events;
using GoodFood.Reporting.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace GoodFood.Reporting.Tests.Events;

/// <summary>
/// Consommation de bout en bout : messages publiés sur RabbitMQ, vue lue dans MongoDB.
/// </summary>
public sealed class ActivityEventsConsumerTests
{
    private const string PaymentId = "0193a5b0-0000-7000-8000-0000000000aa";

    private readonly string _orderId = EventSamples.NewId();

    [Fact]
    public async Task BuildsTheOrderViewFromTheWholeLifecycle()
    {
        await using var context = await ConsumerContext.StartAsync();
        await context.Bus.PublishAsync("order.created", EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(_orderId)));
        await context.Bus.PublishAsync("payment.refused", EventSamples.Envelope("payment.refused", EventSamples.PaymentData(_orderId, EventSamples.NewId(), "refused", "2026-11-18T10:02:00Z")));
        await context.Bus.PublishAsync("payment.accepted", EventSamples.Envelope("payment.accepted", EventSamples.PaymentData(_orderId, PaymentId, "accepted", "2026-11-18T10:05:00Z")));
        await context.Bus.PublishAsync("order.status_changed", EventSamples.Envelope("order.status_changed", EventSamples.OrderStatusChangedData(_orderId, "paid", "2026-11-18T10:05:00Z")));
        await context.Bus.PublishAsync("delivery.status_changed", EventSamples.Envelope("delivery.status_changed", EventSamples.DeliveryStatusChangedData(_orderId, "d-1", "preparing", "in_delivery", "2026-11-18T10:40:00Z"), source: "delivery-service"));
        await context.Bus.PublishAsync("delivery.status_changed", EventSamples.Envelope("delivery.status_changed", EventSamples.DeliveryStatusChangedData(_orderId, "d-1", "in_delivery", "delivered", "2026-11-18T11:00:00Z"), source: "delivery-service"));

        var order = await Eventually.NotNullAsync(
            () => context.Repository.FindAsync(_orderId, CancellationToken.None),
            order => order.Delivery?.StatusDates.ContainsKey("delivered") == true,
            "la livraison n'a pas été enregistrée");

        Assert.Equal("GF-20261118-0001", order.OrderNumber);
        Assert.Equal(EventSamples.RestaurantId, order.RestaurantId);
        Assert.Equal("GoodFood Lyon", order.RestaurantName);
        Assert.Equal(new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc), order.SubmittedAt);
        Assert.Equal(2500, order.Totals!.GrandTotalCents);
        Assert.Equal(["p-burger", "p-fries"], order.Items!.Select(item => item.ProductId));
        Assert.Equal(new DateTime(2026, 11, 18, 10, 5, 0, DateTimeKind.Utc), order.StatusDates["paid"]);
        Assert.Equal(2, order.Payments.Count);
        Assert.Equal(new DateTime(2026, 11, 18, 10, 5, 0, DateTimeKind.Utc), order.Payments[PaymentId].StatusDates["accepted"]);
        Assert.Equal(2500, order.Payments[PaymentId].AmountCents);
        Assert.Equal("d-1", order.Delivery!.DeliveryId);
        Assert.Equal(new DateTime(2026, 11, 18, 10, 40, 0, DateTimeKind.Utc), order.Delivery.StatusDates["in_delivery"]);
        Assert.Equal(new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc), order.Delivery.StatusDates["delivered"]);
        Assert.Equal(5, order.ActivityDates.Count); // 10:00, 10:02, 10:05 (paiement et statut), 10:40, 11:00
    }

    [Fact]
    public async Task CompletesTheViewWhenEventsArriveOutOfOrder()
    {
        await using var context = await ConsumerContext.StartAsync();
        await context.Bus.PublishAsync("payment.accepted", EventSamples.Envelope("payment.accepted", EventSamples.PaymentData(_orderId, PaymentId, "accepted", "2026-11-18T10:05:00Z")));
        await context.Bus.PublishAsync("order.created", EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(_orderId)));

        var order = await Eventually.NotNullAsync(
            () => context.Repository.FindAsync(_orderId, CancellationToken.None),
            order => order.SubmittedAt is not null && order.Payments.Count == 1,
            "la commande et son paiement n'ont pas été réunis");

        Assert.Equal(EventSamples.RestaurantId, order.RestaurantId);
        Assert.Equal(2500, order.Payments[PaymentId].AmountCents);
    }

    [Fact]
    public async Task IgnoresAnEventReceivedTwice()
    {
        await using var context = await ConsumerContext.StartAsync();
        var eventId = EventSamples.NewId();
        await context.Bus.PublishAsync("order.status_changed", EventSamples.Envelope("order.status_changed", EventSamples.OrderStatusChangedData(_orderId, "cancelled", "2026-11-18T10:10:00Z"), eventId));
        // Même identifiant, contenu différent : s'il était retraité, la date changerait.
        await context.Bus.PublishAsync("order.status_changed", EventSamples.Envelope("order.status_changed", EventSamples.OrderStatusChangedData(_orderId, "cancelled", "2026-11-18T23:59:00Z"), eventId));
        // Repère : traité après le doublon (file traitée dans l'ordre)
        await context.Bus.PublishAsync("order.created", EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(_orderId)));

        var order = await Eventually.NotNullAsync(
            () => context.Repository.FindAsync(_orderId, CancellationToken.None),
            order => order.SubmittedAt is not null,
            "le repère n'a pas été traité");

        Assert.Equal(new DateTime(2026, 11, 18, 10, 10, 0, DateTimeKind.Utc), order.StatusDates["cancelled"]);
        var processed = await context.Factory.Database.ProcessedEvents.CountDocumentsAsync(Builders<ProcessedEvent>.Filter.Eq(e => e.Id, eventId));
        Assert.Equal(1, processed);
    }

    [Fact]
    public async Task SendsAnInvalidMessageToTheDeadLetterQueue()
    {
        await using var context = await ConsumerContext.StartAsync();
        await context.Bus.PublishAsync("order.created", EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(_orderId), version: 2));

        await Eventually.TrueAsync(
            async () => await context.Bus.MessageCountAsync(context.Factory.DeadLetterQueue) == 1,
            "le message n'est pas dans la file d'erreurs");

        Assert.Null(await context.Repository.FindAsync(_orderId, CancellationToken.None));
        Assert.Equal(0u, await context.Bus.MessageCountAsync(context.Factory.Queue));
    }

    [Fact]
    public async Task RetriesUntilMongoDbIsBackWithoutLosingTheMessage()
    {
        // Base injoignable dès le démarrage : chaque essai échoue après le délai de sélection
        // du serveur (5 s), puis le consommateur attend 1 s, 2 s... avant de réessayer.
        await using var mongo = TcpRelay.ToMongo(TestEnvironment.MongoConnectionString, enabled: false);
        var factory = new ReportingApiFactory { MongoConnectionString = mongo.ConnectionString };
        try
        {
            await using var context = await ConsumerContext.StartAsync(factory);
            await context.Bus.PublishAsync("order.created", EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(_orderId)));

            // Message remis au consommateur, qui le garde sans l'acquitter ni le refuser
            await Eventually.TrueAsync(
                async () => await context.Bus.MessageCountAsync(factory.Queue) == 0 && mongo.RefusedConnections > 0,
                "le message n'a pas été remis au consommateur pendant la panne");
            await Task.Delay(TimeSpan.FromSeconds(6)); // au moins un essai en échec
            Assert.Equal(0u, await context.Bus.MessageCountAsync(factory.DeadLetterQueue));

            mongo.Enable();

            var order = await Eventually.NotNullAsync(
                () => context.Repository.FindAsync(_orderId, CancellationToken.None),
                order => order.SubmittedAt is not null,
                "le message n'a pas été traité au retour de MongoDB",
                TimeSpan.FromSeconds(60));
            Assert.Equal("GF-20261118-0001", order.OrderNumber);
            Assert.Equal(0u, await context.Bus.MessageCountAsync(factory.Queue));
            Assert.Equal(0u, await context.Bus.MessageCountAsync(factory.DeadLetterQueue));
        }
        finally
        {
            // Base de test créée à travers le relais : la factory ne la supprime pas elle-même
            await new MongoClient(TestEnvironment.MongoConnectionString).DropDatabaseAsync(factory.DatabaseName);
        }
    }

    /// <summary>API démarrée avec son consommateur, et client RabbitMQ pour publier.</summary>
    private sealed class ConsumerContext : IAsyncDisposable
    {
        private ConsumerContext(ReportingApiFactory factory, EventBusClient bus)
        {
            Factory = factory;
            Bus = bus;
        }

        public ReportingApiFactory Factory { get; }

        public EventBusClient Bus { get; }

        public OrderActivityRepository Repository => Factory.Services.GetRequiredService<OrderActivityRepository>();

        public static async Task<ConsumerContext> StartAsync(ReportingApiFactory? factory = null)
        {
            factory ??= new ReportingApiFactory();
            _ = factory.Services; // démarre l'API et son consommateur
            var bus = await EventBusClient.ConnectAsync(factory.Exchange);
            await bus.WaitForConsumerAsync(factory.Queue);
            return new ConsumerContext(factory, bus);
        }

        public async ValueTask DisposeAsync()
        {
            await Bus.DisposeAsync();
            await Factory.DisposeAsync();
        }
    }
}
