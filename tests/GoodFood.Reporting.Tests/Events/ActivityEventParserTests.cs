using System.Text;
using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Events;
using GoodFood.Reporting.Tests.Support;

namespace GoodFood.Reporting.Tests.Events;

public sealed class ActivityEventParserTests
{
    private const string OrderId = "0193a5b0-0000-7000-8000-000000000001";
    private const string PaymentId = "0193a5b0-0000-7000-8000-0000000000aa";

    [Fact]
    public void ReadsOrderCreatedWithoutPersonalData()
    {
        var id = EventSamples.NewId();
        var body = EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(OrderId), id);

        var parsed = Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body));

        Assert.Equal(id, parsed.Id);
        Assert.Equal("order.created", parsed.Type);
        var placed = Assert.IsType<OrderPlaced>(parsed.Change);
        Assert.Equal(OrderId, placed.OrderId);
        Assert.Equal("GF-20261118-0001", placed.OrderNumber);
        Assert.Equal(EventSamples.RestaurantId, placed.RestaurantId);
        Assert.Equal("GoodFood Lyon", placed.RestaurantName);
        Assert.Equal(new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc), placed.SubmittedAt);
        Assert.Equal(DateTimeKind.Utc, placed.SubmittedAt.Kind);
        Assert.Equal("EUR", placed.Currency);
        Assert.Equal(new OrderTotals(2400, 300, 200, 227, 2500), placed.Totals);
        Assert.Equal(
            [("p-burger", "Burger", 2, 1000L, 2000L), ("p-fries", "Frites", 1, 400L, 400L)],
            placed.Items.Select(line => (line.ProductId, line.Name, line.Quantity, line.UnitPriceCents, line.LineTotalCents)));
        Assert.Equal([new OrderLineChoice("Cuisson", "À point")], placed.Items[0].Choices);
        Assert.Empty(placed.Items[1].Choices);
    }

    [Fact]
    public void ConvertsDatesWithAnOffsetToUtc()
    {
        var body = EventSamples.Envelope(
            "order.status_changed",
            EventSamples.OrderStatusChangedData(OrderId, "paid", "2026-11-18T12:30:00+01:00"));

        var change = Assert.IsType<OrderStatusChanged>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Equal(new DateTime(2026, 11, 18, 11, 30, 0, DateTimeKind.Utc), change.ChangedAt);
        Assert.Equal("paid", change.To);
        Assert.Equal(EventSamples.RestaurantId, change.RestaurantId);
    }

    [Theory]
    [InlineData("payment.accepted", "accepted")]
    [InlineData("payment.refused", "refused")]
    [InlineData("payment.refunded", "refunded")]
    public void ReadsPaymentStatusFromTheEventType(string type, string expectedStatus)
    {
        var body = EventSamples.Envelope(type, EventSamples.PaymentData(OrderId, PaymentId.ToUpperInvariant(), expectedStatus, "2026-11-18T10:05:00.000Z"));

        var payment = Assert.IsType<PaymentStatusChanged>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Equal(expectedStatus, payment.Status);
        Assert.Equal(PaymentId, payment.PaymentId);
        Assert.Equal(2500, payment.AmountCents);
        Assert.Equal("stripe", payment.Provider);
        Assert.Equal(new DateTime(2026, 11, 18, 10, 5, 0, DateTimeKind.Utc), payment.At);
    }

    [Fact]
    public void UsesTheEnvelopeDateWhenThePaymentHasNone()
    {
        var body = EventSamples.Envelope("payment.accepted", new
        {
            paymentId = PaymentId,
            orderId = OrderId,
            provider = "none",
            amountCents = 0,
            currency = "EUR",
        });

        var payment = Assert.IsType<PaymentStatusChanged>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Equal(new DateTime(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc), payment.At);
        Assert.Equal(0, payment.AmountCents);
    }

    [Fact]
    public void ReadsDeliveryStatusChanged()
    {
        var body = EventSamples.Envelope(
            "delivery.status_changed",
            EventSamples.DeliveryStatusChangedData(OrderId, "d-1", "in_delivery", "failed", "2026-11-18T12:05:00Z"),
            source: "delivery-service");

        var delivery = Assert.IsType<DeliveryStatusChanged>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Equal("d-1", delivery.DeliveryId);
        Assert.Equal("failed", delivery.To);
        Assert.Equal(EventSamples.RestaurantId, delivery.RestaurantId);
        Assert.Equal(new DateTime(2026, 11, 18, 12, 5, 0, DateTimeKind.Utc), delivery.ChangedAt);
    }

    [Fact]
    public void ReadsDeliveryReadyStatus()
    {
        var body = EventSamples.Envelope(
            "delivery.status_changed",
            EventSamples.DeliveryStatusChangedData(OrderId, "d-1", "preparing", "ready", "2026-11-18T11:50:00Z"),
            source: "delivery-service");

        var delivery = Assert.IsType<DeliveryStatusChanged>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Equal("ready", delivery.To);
    }

    [Fact]
    public void RejectsUnreadableJson()
    {
        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(Encoding.UTF8.GetBytes("{ pas du json")));

        Assert.StartsWith("Message illisible", invalid.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAnEnvelopeWithoutId()
    {
        var body = Encoding.UTF8.GetBytes("""{"type":"order.created","version":1,"data":{}}""");

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « id » manquant", invalid.Reason);
    }

    [Fact]
    public void RejectsAnUnknownVersion()
    {
        var id = EventSamples.NewId();
        var body = EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(OrderId), id, version: 2);

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal(id, invalid.Id);
        Assert.Equal("Version 2 non prise en charge pour order.created", invalid.Reason);
    }

    [Fact]
    public void RejectsAnUnknownEventType()
    {
        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(EventSamples.Envelope("order.deleted", new { orderId = OrderId })));

        Assert.Equal("Type d'événement inconnu : order.deleted", invalid.Reason);
    }

    [Fact]
    public void RejectsAnEnvelopeWithoutData()
    {
        var body = Encoding.UTF8.GetBytes("""{"id":"e-1","type":"order.created","version":1}""");

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « data » manquant ou invalide", invalid.Reason);
    }

    [Fact]
    public void RejectsAnOrderWithoutRestaurant()
    {
        var body = EventSamples.Envelope("order.created", EventSamples.OrderCreatedData(OrderId, restaurantId: ""));

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « restaurantId » manquant", invalid.Reason);
    }

    [Fact]
    public void RejectsANegativeAmount()
    {
        var body = EventSamples.Envelope("payment.accepted", EventSamples.PaymentData(OrderId, PaymentId, "accepted", "2026-11-18T10:05:00Z", amountCents: -1));

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « amountCents » négatif : -1", invalid.Reason);
    }

    [Fact]
    public void RejectsAnAmountThatIsNotInCents()
    {
        var body = Encoding.UTF8.GetBytes(
            $$$"""{"id":"e-1","type":"payment.accepted","version":1,"data":{"paymentId":"{{{PaymentId}}}","orderId":"o-1","provider":"stripe","amountCents":25.5,"currency":"EUR","occurredAt":"2026-11-18T10:05:00Z"}}""");

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.StartsWith("Champ « data » illisible", invalid.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAPaymentIdThatIsNotAUuid()
    {
        // L'identifiant devient une clé du document MongoDB : « a.b » ou « $x » y seraient dangereux.
        var body = EventSamples.Envelope("payment.accepted", EventSamples.PaymentData(OrderId, "$set.x", "accepted", "2026-11-18T10:05:00Z"));

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « paymentId » invalide : $set.x", invalid.Reason);
    }

    [Theory]
    [InlineData("order.status_changed", "shipped")]
    [InlineData("order.status_changed", "created")]
    [InlineData("delivery.status_changed", "lost")]
    public void RejectsAnUnknownStatus(string type, string status)
    {
        object data = type == "order.status_changed"
            ? EventSamples.OrderStatusChangedData(OrderId, status, "2026-11-18T10:05:00Z")
            : EventSamples.DeliveryStatusChangedData(OrderId, "d-1", "scheduled", status, "2026-11-18T10:05:00Z");

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(EventSamples.Envelope(type, data)));

        Assert.Equal($"Statut inconnu dans « to » : {status}", invalid.Reason);
    }

    [Fact]
    public void RejectsALineWithAZeroQuantity()
    {
        var body = EventSamples.Envelope("order.created", new
        {
            orderId = OrderId,
            orderNumber = "GF-1",
            customerId = "c-1",
            restaurantId = "r-1",
            submittedAt = "2026-11-18T10:00:00Z",
            currency = "EUR",
            totals = new { itemsTotalCents = 0, shippingTotalCents = 0, grandTotalCents = 0 },
            items = new[] { new { productId = "p-1", name = "Burger", quantity = 0, unitPriceCents = 1000, lineTotalCents = 0 } },
        });

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « items[0].quantity » invalide : 0", invalid.Reason);
    }

    [Fact]
    public void ReadsALineWithoutChoices()
    {
        var body = OrderCreatedWithLine(new { productId = "p-1", name = "Burger", quantity = 1, unitPriceCents = 1000, lineTotalCents = 1000 });

        var placed = Assert.IsType<OrderPlaced>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Empty(Assert.Single(placed.Items).Choices);
    }

    [Fact]
    public void TrimsTheLabelsOfAChoice()
    {
        var body = OrderCreatedWithLine(new
        {
            productId = "p-1",
            name = "Burger",
            quantity = 1,
            unitPriceCents = 1000,
            lineTotalCents = 1000,
            choices = new[] { new { optionLabel = " Cuisson ", label = "Saignante " } },
        });

        var placed = Assert.IsType<OrderPlaced>(Assert.IsType<ParsedEvent>(ActivityEventParser.Parse(body)).Change);

        Assert.Equal([new OrderLineChoice("Cuisson", "Saignante")], Assert.Single(placed.Items).Choices);
    }

    [Fact]
    public void RejectsAChoiceWithoutLabel()
    {
        var body = OrderCreatedWithLine(new
        {
            productId = "p-1",
            name = "Burger",
            quantity = 1,
            unitPriceCents = 1000,
            lineTotalCents = 1000,
            choices = new[] { new { optionLabel = "Cuisson", label = " " } },
        });

        var invalid = Assert.IsType<InvalidEvent>(ActivityEventParser.Parse(body));

        Assert.Equal("Champ « items[0].choices[0].label » manquant", invalid.Reason);
    }

    private static byte[] OrderCreatedWithLine(object line) => EventSamples.Envelope("order.created", new
    {
        orderId = OrderId,
        orderNumber = "GF-1",
        customerId = "c-1",
        restaurantId = "r-1",
        submittedAt = "2026-11-18T10:00:00Z",
        currency = "EUR",
        totals = new { itemsTotalCents = 1000, shippingTotalCents = 0, grandTotalCents = 1000 },
        items = new[] { line },
    });
}
