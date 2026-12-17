using MongoDB.Bson.Serialization.Attributes;

namespace GoodFood.Reporting.Api.Activity;

/// <summary>
/// Vue de lecture d'une commande (collection <c>order_activity</c>) : tout ce que le Reporting
/// sait d'une commande, de sa création à sa livraison, construit à partir des événements.
/// </summary>
/// <remarks>
/// Les événements peuvent arriver dans le désordre (un paiement avant la création de la
/// commande, par exemple) : chaque événement complète le document sans dépendre des autres.
/// Les champs issus de <c>order.created</c> restent donc absents tant que cet événement n'a
/// pas été reçu. Aucune donnée personnelle n'est copiée (ni nom, ni adresse, ni téléphone).
/// </remarks>
[BsonIgnoreExtraElements]
internal sealed class OrderActivity
{
    /// <summary>Identifiant de la commande (celui de la Commande).</summary>
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("orderNumber")]
    public string? OrderNumber { get; set; }

    [BsonElement("restaurantId")]
    public string? RestaurantId { get; set; }

    [BsonElement("restaurantName")]
    public string? RestaurantName { get; set; }

    /// <summary>Identifiant (pseudonyme) du client, pour les préférences clients.</summary>
    [BsonElement("customerId")]
    public string? CustomerId { get; set; }

    [BsonElement("submittedAt")]
    public DateTime? SubmittedAt { get; set; }

    [BsonElement("currency")]
    public string? Currency { get; set; }

    [BsonElement("totals")]
    public OrderTotalsDocument? Totals { get; set; }

    [BsonElement("items")]
    public List<OrderLineDocument>? Items { get; set; }

    /// <summary>Date de passage de la commande à chaque statut (<c>paid</c>, <c>cancelled</c>...).</summary>
    [BsonElement("statusDates")]
    public Dictionary<string, DateTime> StatusDates { get; set; } = [];

    /// <summary>Paiements de la commande, par identifiant de paiement.</summary>
    [BsonElement("payments")]
    public Dictionary<string, PaymentActivity> Payments { get; set; } = [];

    [BsonElement("delivery")]
    public DeliveryActivity? Delivery { get; set; }

    /// <summary>
    /// Toutes les dates d'activité de la commande : sert à retrouver les commandes concernées
    /// par une période (index <c>restaurantId</c> + <c>activityDates</c>).
    /// </summary>
    [BsonElement("activityDates")]
    public List<DateTime> ActivityDates { get; set; } = [];

    [BsonElement("updatedAt")]
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Montants d'une commande, en centimes.</summary>
[BsonIgnoreExtraElements]
internal sealed class OrderTotalsDocument
{
    [BsonElement("itemsTotalCents")]
    public long ItemsTotalCents { get; set; }

    [BsonElement("shippingTotalCents")]
    public long ShippingTotalCents { get; set; }

    [BsonElement("discountTotalCents")]
    public long DiscountTotalCents { get; set; }

    [BsonElement("taxTotalCents")]
    public long TaxTotalCents { get; set; }

    [BsonElement("grandTotalCents")]
    public long GrandTotalCents { get; set; }
}

/// <summary>Produit commandé.</summary>
[BsonIgnoreExtraElements]
internal sealed class OrderLineDocument
{
    [BsonElement("productId")]
    public string ProductId { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("quantity")]
    public int Quantity { get; set; }

    [BsonElement("unitPriceCents")]
    public long UnitPriceCents { get; set; }

    [BsonElement("lineTotalCents")]
    public long LineTotalCents { get; set; }

    /// <summary>Choix du client pour les options du produit (vide pour les commandes reçues avant SCRUM-107).</summary>
    [BsonElement("choices")]
    public List<OrderLineChoiceDocument> Choices { get; set; } = [];
}

/// <summary>Choix d'un client pour une option d'un produit.</summary>
[BsonIgnoreExtraElements]
internal sealed class OrderLineChoiceDocument
{
    [BsonElement("optionLabel")]
    public string OptionLabel { get; set; } = string.Empty;

    [BsonElement("label")]
    public string Label { get; set; } = string.Empty;
}

/// <summary>Paiement d'une commande.</summary>
[BsonIgnoreExtraElements]
internal sealed class PaymentActivity
{
    [BsonElement("amountCents")]
    public long AmountCents { get; set; }

    [BsonElement("currency")]
    public string? Currency { get; set; }

    [BsonElement("provider")]
    public string? Provider { get; set; }

    /// <summary>Date de chaque statut atteint (<c>accepted</c>, <c>refused</c>, <c>refunded</c>).</summary>
    [BsonElement("statusDates")]
    public Dictionary<string, DateTime> StatusDates { get; set; } = [];
}

/// <summary>Livraison d'une commande.</summary>
[BsonIgnoreExtraElements]
internal sealed class DeliveryActivity
{
    [BsonElement("deliveryId")]
    public string? DeliveryId { get; set; }

    /// <summary>Date de chaque statut atteint (<c>in_delivery</c>, <c>delivered</c>...).</summary>
    [BsonElement("statusDates")]
    public Dictionary<string, DateTime> StatusDates { get; set; } = [];
}
