using System.Text.Json;
using GoodFood.Reporting.Api.Activity;

namespace GoodFood.Reporting.Api.Events;

/// <summary>Résultat de la lecture d'un message de l'Event Bus.</summary>
internal abstract record ParseResult;

/// <summary>Message lisible : événement et changement d'activité qu'il porte.</summary>
internal sealed record ParsedEvent(string Id, string Type, ActivityChange Change) : ParseResult;

/// <summary>Message refusé (destiné à la file d'erreurs), avec la raison du refus.</summary>
internal sealed record InvalidEvent(string? Id, string? Type, string Reason) : ParseResult;

/// <summary>
/// Lit les messages de l'Event Bus (enveloppe <c>{id, type, version, occurredAt, source, data}</c>)
/// et les traduit en changements d'activité. Fonction pure : aucun accès réseau ni base.
/// </summary>
/// <remarks>
/// Contrats lus : <c>order.created</c>, <c>order.status_changed</c>, <c>payment.accepted</c>,
/// <c>payment.refused</c>, <c>payment.refunded</c> (Commande) et <c>delivery.status_changed</c>
/// (Livraison), tous en version 1. Voir <c>docs/EVENTS.md</c>.
/// </remarks>
internal static class ActivityEventParser
{
    public const int SupportedVersion = 1;

    public const string OrderCreated = "order.created";
    public const string OrderStatusChanged = "order.status_changed";
    public const string PaymentAccepted = "payment.accepted";
    public const string PaymentRefused = "payment.refused";
    public const string PaymentRefunded = "payment.refunded";
    public const string DeliveryStatusChanged = "delivery.status_changed";

    /// <summary>Types d'événements consommés (clés de routage liées à la file).</summary>
    public static readonly IReadOnlyList<string> ConsumedTypes =
    [
        OrderCreated, OrderStatusChanged, PaymentAccepted, PaymentRefused, PaymentRefunded, DeliveryStatusChanged,
    ];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ParseResult Parse(ReadOnlySpan<byte> body)
    {
        EnvelopeDto? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<EnvelopeDto>(body, Json);
        }
        catch (JsonException exception)
        {
            return new InvalidEvent(null, null, $"Message illisible : {exception.Message}");
        }

        if (envelope is null)
        {
            return new InvalidEvent(null, null, "Message vide");
        }

        var id = envelope.Id;
        var type = envelope.Type;
        if (string.IsNullOrWhiteSpace(id))
        {
            return new InvalidEvent(null, type, "Champ « id » manquant");
        }

        if (string.IsNullOrWhiteSpace(type))
        {
            return new InvalidEvent(id, null, "Champ « type » manquant");
        }

        if (envelope.Version != SupportedVersion)
        {
            return new InvalidEvent(id, type, $"Version {envelope.Version?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "absente"} non prise en charge pour {type}");
        }

        if (envelope.Data is not { ValueKind: JsonValueKind.Object } data)
        {
            return new InvalidEvent(id, type, "Champ « data » manquant ou invalide");
        }

        try
        {
            ActivityChange change = type switch
            {
                OrderCreated => ReadOrderCreated(data),
                OrderStatusChanged => ReadOrderStatusChanged(data),
                PaymentAccepted => ReadPayment(data, PaymentStatuses.Accepted, envelope.OccurredAt),
                PaymentRefused => ReadPayment(data, PaymentStatuses.Refused, envelope.OccurredAt),
                PaymentRefunded => ReadPayment(data, PaymentStatuses.Refunded, envelope.OccurredAt),
                DeliveryStatusChanged => ReadDeliveryStatusChanged(data),
                _ => throw new InvalidEventDataException($"Type d'événement inconnu : {type}"),
            };
            return new ParsedEvent(id, type, change);
        }
        catch (InvalidEventDataException exception)
        {
            return new InvalidEvent(id, type, exception.Message);
        }
        catch (JsonException exception)
        {
            return new InvalidEvent(id, type, $"Champ « data » illisible : {exception.Message}");
        }
    }

    private static OrderPlaced ReadOrderCreated(JsonElement data)
    {
        var dto = Deserialize<OrderCreatedDto>(data);
        var totals = dto.Totals ?? throw Missing("totals");
        var items = dto.Items ?? throw Missing("items");
        return new OrderPlaced(
            OrderId: Required(dto.OrderId, "orderId"),
            OrderNumber: Required(dto.OrderNumber, "orderNumber"),
            RestaurantId: Required(dto.RestaurantId, "restaurantId"),
            RestaurantName: string.IsNullOrWhiteSpace(dto.RestaurantName) ? null : dto.RestaurantName,
            CustomerId: Required(dto.CustomerId, "customerId"),
            SubmittedAt: Date(dto.SubmittedAt, "submittedAt"),
            Currency: Required(dto.Currency, "currency"),
            Totals: new OrderTotals(
                ItemsTotalCents: Amount(totals.ItemsTotalCents, "totals.itemsTotalCents"),
                ShippingTotalCents: Amount(totals.ShippingTotalCents, "totals.shippingTotalCents"),
                DiscountTotalCents: Amount(totals.DiscountTotalCents ?? 0, "totals.discountTotalCents"),
                TaxTotalCents: Amount(totals.TaxTotalCents ?? 0, "totals.taxTotalCents"),
                GrandTotalCents: Amount(totals.GrandTotalCents, "totals.grandTotalCents")),
            Items: [.. items.Select((item, index) => ReadLine(item, $"items[{index}]"))]);
    }

    private static OrderLine ReadLine(OrderLineDto? item, string path)
    {
        if (item is null)
        {
            throw Missing(path);
        }

        var quantity = item.Quantity ?? throw Missing($"{path}.quantity");
        if (quantity <= 0)
        {
            throw new InvalidEventDataException($"Champ « {path}.quantity » invalide : {quantity}");
        }

        return new OrderLine(
            ProductId: Required(item.ProductId, $"{path}.productId"),
            Name: Required(item.Name, $"{path}.name"),
            Quantity: quantity,
            UnitPriceCents: Amount(item.UnitPriceCents, $"{path}.unitPriceCents"),
            LineTotalCents: Amount(item.LineTotalCents, $"{path}.lineTotalCents"),
            Choices: [.. (item.Choices ?? []).Select((choice, index) => ReadChoice(choice, $"{path}.choices[{index}]"))]);
    }

    /// <summary>Choix d'option (facultatif dans le contrat : absent, la ligne n'a pas de choix).</summary>
    private static OrderLineChoice ReadChoice(OrderLineChoiceDto? choice, string path) =>
        choice is null
            ? throw Missing(path)
            : new OrderLineChoice(
                OptionLabel: Required(choice.OptionLabel, $"{path}.optionLabel").Trim(),
                Label: Required(choice.Label, $"{path}.label").Trim());

    private static Activity.OrderStatusChanged ReadOrderStatusChanged(JsonElement data)
    {
        var dto = Deserialize<OrderStatusChangedDto>(data);
        return new Activity.OrderStatusChanged(
            OrderId: Required(dto.OrderId, "orderId"),
            RestaurantId: Required(dto.RestaurantId, "restaurantId"),
            To: Status(dto.To, "to", OrderStatuses.All),
            ChangedAt: Date(dto.ChangedAt, "changedAt"));
    }

    private static PaymentStatusChanged ReadPayment(JsonElement data, string status, DateTimeOffset? envelopeOccurredAt)
    {
        var dto = Deserialize<PaymentDto>(data);
        var paymentId = Required(dto.PaymentId, "paymentId");
        // L'identifiant sert de clé dans le document : on n'accepte qu'un UUID.
        if (!Guid.TryParse(paymentId, out var paymentGuid))
        {
            throw new InvalidEventDataException($"Champ « paymentId » invalide : {paymentId}");
        }

        return new PaymentStatusChanged(
            OrderId: Required(dto.OrderId, "orderId"),
            PaymentId: paymentGuid.ToString("D"),
            Status: status,
            AmountCents: Amount(dto.AmountCents, "amountCents"),
            Currency: Required(dto.Currency, "currency"),
            Provider: Required(dto.Provider, "provider"),
            At: Date(dto.OccurredAt ?? envelopeOccurredAt, "occurredAt"));
    }

    private static Activity.DeliveryStatusChanged ReadDeliveryStatusChanged(JsonElement data)
    {
        var dto = Deserialize<DeliveryStatusChangedDto>(data);
        return new Activity.DeliveryStatusChanged(
            OrderId: Required(dto.OrderId, "orderId"),
            DeliveryId: Required(dto.DeliveryId, "deliveryId"),
            RestaurantId: Required(dto.RestaurantId, "restaurantId"),
            To: Status(dto.To, "to", DeliveryStatuses.All),
            ChangedAt: Date(dto.ChangedAt, "changedAt"));
    }

    private static T Deserialize<T>(JsonElement data)
        where T : class =>
        data.Deserialize<T>(Json) ?? throw new InvalidEventDataException("Champ « data » vide");

    private static string Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw Missing(field) : value;

    private static long Amount(long? value, string field) => value switch
    {
        null => throw Missing(field),
        < 0 => throw new InvalidEventDataException($"Champ « {field} » négatif : {value}"),
        _ => value.Value,
    };

    private static DateTime Date(DateTimeOffset? value, string field) =>
        value?.UtcDateTime ?? throw Missing(field);

    private static string Status(string? value, string field, IReadOnlySet<string> allowed)
    {
        var status = Required(value, field);
        // Le statut sert de clé dans le document : seules les valeurs connues sont acceptées.
        return allowed.Contains(status)
            ? status
            : throw new InvalidEventDataException($"Statut inconnu dans « {field} » : {status}");
    }

    private static InvalidEventDataException Missing(string field) => new($"Champ « {field} » manquant");

    private sealed class InvalidEventDataException(string message) : Exception(message);

    private sealed record EnvelopeDto(string? Id, string? Type, int? Version, DateTimeOffset? OccurredAt, string? Source, JsonElement? Data);

    private sealed record OrderCreatedDto(
        string? OrderId,
        string? OrderNumber,
        string? CustomerId,
        string? RestaurantId,
        string? RestaurantName,
        DateTimeOffset? SubmittedAt,
        string? Currency,
        OrderTotalsDto? Totals,
        List<OrderLineDto?>? Items);

    private sealed record OrderTotalsDto(
        long? ItemsTotalCents,
        long? ShippingTotalCents,
        long? DiscountTotalCents,
        long? TaxTotalCents,
        long? GrandTotalCents);

    private sealed record OrderLineDto(
        string? ProductId,
        string? Name,
        int? Quantity,
        long? UnitPriceCents,
        long? LineTotalCents,
        List<OrderLineChoiceDto?>? Choices);

    private sealed record OrderLineChoiceDto(string? OptionLabel, string? Label);

    private sealed record OrderStatusChangedDto(string? OrderId, string? RestaurantId, string? To, DateTimeOffset? ChangedAt);

    private sealed record PaymentDto(
        string? PaymentId,
        string? OrderId,
        string? Provider,
        long? AmountCents,
        string? Currency,
        DateTimeOffset? OccurredAt);

    private sealed record DeliveryStatusChangedDto(
        string? DeliveryId,
        string? OrderId,
        string? RestaurantId,
        string? To,
        DateTimeOffset? ChangedAt);
}
