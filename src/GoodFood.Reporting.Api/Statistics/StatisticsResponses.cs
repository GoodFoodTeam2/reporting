namespace GoodFood.Reporting.Api.Statistics;

/// <summary>Commandes d'une période.</summary>
/// <param name="Placed">Commandes passées (validées par le client, payées ou non).</param>
/// <param name="Paid">Commandes passées au statut payé.</param>
/// <param name="Cancelled">Commandes annulées.</param>
/// <param name="Completed">Commandes terminées.</param>
/// <param name="AverageBasketCents">Panier moyen des commandes payées, en centimes (<c>null</c> sans commande payée).</param>
public sealed record OrderMetrics(int Placed, int Paid, int Cancelled, int Completed, long? AverageBasketCents);

/// <summary>Paiements d'une période (montants en centimes).</summary>
/// <param name="Accepted">Paiements acceptés.</param>
/// <param name="AcceptedAmountCents">Montant des paiements acceptés.</param>
/// <param name="Refused">Paiements refusés (le client peut avoir réessayé).</param>
/// <param name="Refunded">Paiements remboursés.</param>
/// <param name="RefundedAmountCents">Montant remboursé.</param>
/// <param name="NetRevenueCents">Chiffre d'affaires encaissé : accepté moins remboursé.</param>
public sealed record PaymentMetrics(
    int Accepted,
    long AcceptedAmountCents,
    int Refused,
    int Refunded,
    long RefundedAmountCents,
    long NetRevenueCents);

/// <summary>Livraisons d'une période.</summary>
/// <param name="Delivered">Livraisons effectuées.</param>
/// <param name="Failed">Livraisons en échec.</param>
/// <param name="Cancelled">Livraisons annulées.</param>
/// <param name="AverageDeliveryMinutes">Durée moyenne entre le départ du livreur et la livraison, en minutes (<c>null</c> sans livraison effectuée).</param>
public sealed record DeliveryMetrics(int Delivered, int Failed, int Cancelled, double? AverageDeliveryMinutes);

/// <summary>Statistiques d'une période du découpage.</summary>
/// <param name="Start">Premier jour de la période (inclus).</param>
/// <param name="End">Dernier jour de la période (inclus) ; les périodes du bord sont tronquées à la demande.</param>
/// <param name="Orders">Commandes.</param>
/// <param name="Payments">Paiements.</param>
/// <param name="Deliveries">Livraisons.</param>
public sealed record PeriodStatistics(DateOnly Start, DateOnly End, OrderMetrics Orders, PaymentMetrics Payments, DeliveryMetrics Deliveries);

/// <summary>Totaux sur toute la période demandée.</summary>
/// <param name="Orders">Commandes.</param>
/// <param name="Payments">Paiements.</param>
/// <param name="Deliveries">Livraisons.</param>
public sealed record ActivityTotals(OrderMetrics Orders, PaymentMetrics Payments, DeliveryMetrics Deliveries);

/// <summary>Activité (commandes, paiements, livraisons) sur une période, découpée dans le temps.</summary>
/// <param name="From">Premier jour (inclus).</param>
/// <param name="To">Dernier jour (inclus).</param>
/// <param name="Period">Découpage : <c>day</c>, <c>week</c> (lundi au dimanche) ou <c>month</c>.</param>
/// <param name="TimeZone">Fuseau horaire des dates.</param>
/// <param name="RestaurantId">Restaurant concerné, <c>null</c> pour tous les restaurants (administrateur).</param>
/// <param name="Totals">Totaux de la période.</param>
/// <param name="Periods">Statistiques de chaque période du découpage, y compris les périodes sans activité.</param>
public sealed record ActivityStatisticsResponse(
    DateOnly From,
    DateOnly To,
    string Period,
    string TimeZone,
    string? RestaurantId,
    ActivityTotals Totals,
    IReadOnlyList<PeriodStatistics> Periods);

/// <summary>Activité d'un restaurant sur la période.</summary>
/// <param name="RestaurantId">Identifiant du restaurant.</param>
/// <param name="RestaurantName">Nom du restaurant (tel que publié par la Commande), si connu.</param>
/// <param name="Orders">Commandes.</param>
/// <param name="Payments">Paiements.</param>
/// <param name="Deliveries">Livraisons.</param>
public sealed record RestaurantStatistics(
    string RestaurantId,
    string? RestaurantName,
    OrderMetrics Orders,
    PaymentMetrics Payments,
    DeliveryMetrics Deliveries);

/// <summary>Activité par restaurant sur une période.</summary>
/// <param name="From">Premier jour (inclus).</param>
/// <param name="To">Dernier jour (inclus).</param>
/// <param name="TimeZone">Fuseau horaire des dates.</param>
/// <param name="Restaurants">Restaurants ayant eu une activité, du plus gros chiffre d'affaires au plus petit.</param>
public sealed record RestaurantStatisticsResponse(
    DateOnly From,
    DateOnly To,
    string TimeZone,
    IReadOnlyList<RestaurantStatistics> Restaurants);
