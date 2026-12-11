namespace GoodFood.Reporting.Api.Activity;

/// <summary>
/// Changement d'activité d'une commande, tiré d'un événement de l'Event Bus. Chaque
/// changement est appliqué à la vue <see cref="OrderActivity"/> de sa commande.
/// </summary>
internal abstract record ActivityChange(string OrderId);

/// <summary>Commande validée (<c>order.created</c>), pas encore payée.</summary>
internal sealed record OrderPlaced(
    string OrderId,
    string OrderNumber,
    string RestaurantId,
    string? RestaurantName,
    string CustomerId,
    DateTime SubmittedAt,
    string Currency,
    OrderTotals Totals,
    IReadOnlyList<OrderLine> Items) : ActivityChange(OrderId);

/// <summary>Montants d'une commande, en centimes.</summary>
internal sealed record OrderTotals(
    long ItemsTotalCents,
    long ShippingTotalCents,
    long DiscountTotalCents,
    long TaxTotalCents,
    long GrandTotalCents);

/// <summary>Ligne d'une commande (produit commandé).</summary>
/// <param name="ProductId">Identifiant du produit (catalogue).</param>
/// <param name="Name">Nom du produit au moment de la commande.</param>
/// <param name="Quantity">Quantité commandée (&gt; 0).</param>
/// <param name="UnitPriceCents">Prix unitaire, options comprises.</param>
/// <param name="LineTotalCents">Total de la ligne.</param>
/// <param name="Choices">Choix du client pour les options du produit (préférences clients).</param>
internal sealed record OrderLine(
    string ProductId,
    string Name,
    int Quantity,
    long UnitPriceCents,
    long LineTotalCents,
    IReadOnlyList<OrderLineChoice> Choices);

/// <summary>Choix d'un client pour une option d'un produit (ex. « Cuisson » : « À point »).</summary>
internal sealed record OrderLineChoice(string OptionLabel, string Label);

/// <summary>Changement de statut d'une commande (<c>order.status_changed</c>).</summary>
internal sealed record OrderStatusChanged(
    string OrderId,
    string RestaurantId,
    string To,
    DateTime ChangedAt) : ActivityChange(OrderId);

/// <summary>Paiement accepté, refusé ou remboursé (<c>payment.*</c>).</summary>
internal sealed record PaymentStatusChanged(
    string OrderId,
    string PaymentId,
    string Status,
    long AmountCents,
    string Currency,
    string Provider,
    DateTime At) : ActivityChange(OrderId);

/// <summary>Changement de statut d'une livraison (<c>delivery.status_changed</c>).</summary>
internal sealed record DeliveryStatusChanged(
    string OrderId,
    string DeliveryId,
    string RestaurantId,
    string To,
    DateTime ChangedAt) : ActivityChange(OrderId);

/// <summary>Statuts de commande publiés par la Commande dans <c>order.status_changed</c>.</summary>
internal static class OrderStatuses
{
    public const string Paid = "paid";
    public const string Preparing = "preparing";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal) { Paid, Preparing, Completed, Cancelled };
}

/// <summary>Statuts de paiement, un par type d'événement <c>payment.*</c>.</summary>
internal static class PaymentStatuses
{
    public const string Accepted = "accepted";
    public const string Refused = "refused";
    public const string Refunded = "refunded";
}

/// <summary>Statuts de livraison publiés par la Livraison.</summary>
internal static class DeliveryStatuses
{
    public const string PendingPayment = "pending_payment";
    public const string Scheduled = "scheduled";
    public const string Preparing = "preparing";
    /// <summary>Commande prête au restaurant, en attente du livreur.</summary>
    public const string Ready = "ready";
    public const string InDelivery = "in_delivery";
    public const string Delivered = "delivered";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        PendingPayment, Scheduled, Preparing, Ready, InDelivery, Delivered, Failed, Cancelled,
    };
}
