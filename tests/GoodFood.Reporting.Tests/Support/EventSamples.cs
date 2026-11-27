using System.Text.Json;

namespace GoodFood.Reporting.Tests.Support;

/// <summary>
/// Messages conformes aux contrats publiés par la Commande et la Livraison (version 1).
/// </summary>
internal static class EventSamples
{
    public const string RestaurantId = "0193a5b0-0000-7000-8000-0000000000f1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string NewId() => Guid.CreateVersion7().ToString();

    public static byte[] Envelope(string type, object data, string? id = null, int version = 1, string source = "order-service") =>
        JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                id = id ?? NewId(),
                type,
                version,
                occurredAt = "2026-11-18T10:00:00.000Z",
                source,
                data,
            },
            Json);

    public static object OrderCreatedData(string orderId, string restaurantId = RestaurantId, string submittedAt = "2026-11-18T10:00:00.000Z") => new
    {
        orderId,
        orderNumber = "GF-20261118-0001",
        status = "created",
        customerId = "0193a5b0-0000-7000-8000-0000000c0001",
        restaurantId,
        restaurantName = "GoodFood Lyon",
        submittedAt,
        currency = "EUR",
        totals = new
        {
            itemsTotalCents = 2400,
            shippingTotalCents = 300,
            discountTotalCents = 200,
            taxTotalCents = 227,
            grandTotalCents = 2500,
        },
        items = new object[]
        {
            new
            {
                productId = "p-burger",
                name = "Burger",
                quantity = 2,
                unitPriceCents = 1000,
                lineTotalCents = 2000,
                choices = new[] { new { optionLabel = "Cuisson", label = "À point" } },
            },
            new { productId = "p-fries", name = "Frites", quantity = 1, unitPriceCents = 400, lineTotalCents = 400, choices = Array.Empty<object>() },
        },
        promotions = Array.Empty<object>(),
        delivery = new
        {
            address = new { line1 = "1 rue de la Paix", postalCode = "69001", city = "Lyon", countryIsoCode = "FR" },
            contact = new { firstName = "Jeanne", lastName = "Martin", phone = "+33600000000" },
        },
    };

    public static object OrderStatusChangedData(string orderId, string to, string changedAt, string from = "created", string restaurantId = RestaurantId) => new
    {
        orderId,
        orderNumber = "GF-20261118-0001",
        customerId = "0193a5b0-0000-7000-8000-0000000c0001",
        restaurantId,
        from,
        to,
        changedAt,
        currency = "EUR",
        grandTotalCents = 2500,
    };

    public static object PaymentData(string orderId, string paymentId, string status, string occurredAt, long amountCents = 2500) => new
    {
        paymentId,
        orderId,
        provider = "stripe",
        status,
        amountCents,
        currency = "EUR",
        failureReason = (string?)null,
        occurredAt,
    };

    public static object DeliveryStatusChangedData(string orderId, string deliveryId, string from, string to, string changedAt, string restaurantId = RestaurantId) => new
    {
        deliveryId,
        orderId,
        orderNumber = "GF-20261118-0001",
        restaurantId,
        customerId = "0193a5b0-0000-7000-8000-0000000c0001",
        from,
        to,
        changedAt,
        reason = to == "failed" ? "Client absent" : null,
    };
}
