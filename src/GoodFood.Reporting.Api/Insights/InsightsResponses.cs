namespace GoodFood.Reporting.Api.Insights;

/// <summary>Ventes d'un produit sur la période et tendance par rapport à la période précédente.</summary>
/// <param name="ProductId">Identifiant du produit (catalogue).</param>
/// <param name="Name">Nom du produit dans la commande la plus récente.</param>
/// <param name="Quantity">Quantité vendue.</param>
/// <param name="RevenueCents">Chiffre d'affaires des lignes du produit (prix des options compris, hors frais de livraison et remises sur la commande).</param>
/// <param name="Orders">Commandes contenant le produit.</param>
/// <param name="Customers">Clients distincts ayant acheté le produit.</param>
/// <param name="RepeatCustomers">Clients l'ayant acheté dans au moins deux commandes de la période.</param>
/// <param name="PreviousQuantity">Quantité vendue sur la période précédente.</param>
/// <param name="QuantityChangePercent">Évolution de la quantité en %, 1 décimale (<c>null</c> si rien n'était vendu sur la période précédente).</param>
/// <param name="Trend"><c>up</c>, <c>down</c>, <c>stable</c> ou <c>new</c> (pas de vente sur la période précédente).</param>
public sealed record ProductInsight(
    string ProductId,
    string Name,
    int Quantity,
    long RevenueCents,
    int Orders,
    int Customers,
    int RepeatCustomers,
    int PreviousQuantity,
    double? QuantityChangePercent,
    string Trend);

/// <summary>Produits les plus vendus et leurs tendances.</summary>
/// <param name="From">Premier jour (inclus).</param>
/// <param name="To">Dernier jour (inclus).</param>
/// <param name="PreviousFrom">Premier jour de la période de comparaison (inclus).</param>
/// <param name="PreviousTo">Dernier jour de la période de comparaison (inclus), veille de <paramref name="From"/>.</param>
/// <param name="TimeZone">Fuseau horaire des dates.</param>
/// <param name="RestaurantId">Restaurant concerné, <c>null</c> pour tous les restaurants (administrateur).</param>
/// <param name="Orders">Commandes vendues sur la période (payées, non annulées).</param>
/// <param name="Products">Produits vendus sur l'une ou l'autre période, du plus vendu au moins vendu, limités à <c>limit</c>.</param>
public sealed record ProductInsightsResponse(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string TimeZone,
    string? RestaurantId,
    int Orders,
    IReadOnlyList<ProductInsight> Products);

/// <summary>Fidélité des clients sur la période.</summary>
/// <param name="Total">Clients distincts ayant commandé.</param>
/// <param name="Returning">Clients ayant commandé au moins deux fois.</param>
/// <param name="ReturningRatePercent">Part des clients revenus, en %, 1 décimale (<c>null</c> sans client).</param>
/// <param name="AverageOrdersPerCustomer">Commandes par client, 2 décimales (<c>null</c> sans client).</param>
public sealed record CustomerLoyalty(int Total, int Returning, double? ReturningRatePercent, double? AverageOrdersPerCustomer);

/// <summary>Valeur choisie pour une option.</summary>
/// <param name="Label">Valeur choisie (ex. « À point »).</param>
/// <param name="Quantity">Produits commandés avec cette valeur.</param>
/// <param name="SharePercent">Part parmi les choix de l'option, en %, 1 décimale.</param>
public sealed record ChoicePreference(string Label, int Quantity, double SharePercent);

/// <summary>Choix des clients pour une option, tous produits confondus.</summary>
/// <param name="Option">Libellé de l'option (ex. « Cuisson »).</param>
/// <param name="Quantity">Produits commandés avec un choix pour cette option.</param>
/// <param name="Choices">Valeurs choisies, de la plus demandée à la moins demandée.</param>
public sealed record OptionPreference(string Option, int Quantity, IReadOnlyList<ChoicePreference> Choices);

/// <summary>Commandes d'un jour de la semaine.</summary>
/// <param name="Day"><c>monday</c> … <c>sunday</c>.</param>
/// <param name="Orders">Commandes passées ce jour-là.</param>
/// <param name="SharePercent">Part des commandes, en %, 1 décimale.</param>
public sealed record WeekdayPreference(string Day, int Orders, double SharePercent);

/// <summary>Commandes d'une heure de la journée.</summary>
/// <param name="Hour">Heure locale (0 à 23) : de <c>hour</c>:00 à <c>hour</c>:59.</param>
/// <param name="Orders">Commandes passées dans cette heure.</param>
/// <param name="SharePercent">Part des commandes, en %, 1 décimale.</param>
public sealed record HourPreference(int Hour, int Orders, double SharePercent);

/// <summary>Préférences des clients sur la période.</summary>
/// <param name="From">Premier jour (inclus).</param>
/// <param name="To">Dernier jour (inclus).</param>
/// <param name="TimeZone">Fuseau horaire des dates, jours et heures.</param>
/// <param name="RestaurantId">Restaurant concerné, <c>null</c> pour tous les restaurants (administrateur).</param>
/// <param name="Orders">Commandes vendues sur la période (payées, non annulées).</param>
/// <param name="Customers">Fidélité des clients.</param>
/// <param name="Options">Choix des clients par option, de l'option la plus choisie à la moins choisie.</param>
/// <param name="Weekdays">Commandes par jour de la semaine, du lundi au dimanche.</param>
/// <param name="Hours">Commandes par heure, de 0 h à 23 h.</param>
public sealed record PreferenceInsightsResponse(
    DateOnly From,
    DateOnly To,
    string TimeZone,
    string? RestaurantId,
    int Orders,
    CustomerLoyalty Customers,
    IReadOnlyList<OptionPreference> Options,
    IReadOnlyList<WeekdayPreference> Weekdays,
    IReadOnlyList<HourPreference> Hours);
