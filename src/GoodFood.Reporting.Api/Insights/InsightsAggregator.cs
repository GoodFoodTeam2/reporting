using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Statistics;

namespace GoodFood.Reporting.Api.Insights;

/// <summary>
/// Indicateurs d'aide à la décision calculés à partir des vues des commandes. Fonctions pures :
/// mêmes entrées, même résultat, sans accès à la base ni à l'horloge.
/// </summary>
/// <remarks>
/// Une commande est une <b>vente</b> de la période si elle est passée au statut <c>paid</c>
/// dans la période et n'a jamais été annulée. Les commandes dont le détail n'est pas encore
/// connu (<c>order.created</c> pas encore reçu) sont ignorées.
/// </remarks>
internal static class InsightsAggregator
{
    private static readonly DayOfWeek[] Week =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    /// <summary>Produits vendus sur la période, du plus vendu au moins vendu, avec leur tendance.</summary>
    public static ProductInsightsResponse Products(
        IEnumerable<OrderActivity> orders,
        InsightsQuery query,
        TimeZoneInfo timeZone,
        string? restaurantId)
    {
        var all = orders as IReadOnlyCollection<OrderActivity> ?? [.. orders];
        var current = Sales(all, ActivityAggregator.UtcRange(query.Current, timeZone)).ToList();
        var previous = Sales(all, ActivityAggregator.UtcRange(query.Previous, timeZone));

        var products = new Dictionary<string, ProductAccumulator>(StringComparer.Ordinal);
        foreach (var (order, paidAt) in current)
        {
            foreach (var line in order.Items!.GroupBy(line => line.ProductId, StringComparer.Ordinal))
            {
                var product = Product(products, line.Key);
                product.Quantity += line.Sum(item => item.Quantity);
                product.RevenueCents += line.Sum(item => item.LineTotalCents);
                product.Orders++;
                product.Customers[order.CustomerId!] = product.Customers.GetValueOrDefault(order.CustomerId!) + 1;
                product.Rename(line.First().Name, paidAt);
            }
        }

        foreach (var (order, paidAt) in previous)
        {
            foreach (var line in order.Items!)
            {
                var product = Product(products, line.ProductId);
                product.PreviousQuantity += line.Quantity;
                product.Rename(line.Name, paidAt);
            }
        }

        return new ProductInsightsResponse(
            query.From,
            query.To,
            query.PreviousFrom,
            query.PreviousTo,
            timeZone.Id,
            restaurantId,
            current.Count,
            [.. products
                .Select(product => product.Value.ToInsight(product.Key))
                .OrderByDescending(product => product.Quantity)
                .ThenByDescending(product => product.RevenueCents)
                .ThenByDescending(product => product.PreviousQuantity)
                .ThenBy(product => product.ProductId, StringComparer.Ordinal)
                .Take(query.Limit)]);
    }

    /// <summary>Fidélité, choix d'options et moments de commande des clients sur la période.</summary>
    public static PreferenceInsightsResponse Preferences(
        IEnumerable<OrderActivity> orders,
        InsightsQuery query,
        TimeZoneInfo timeZone,
        string? restaurantId)
    {
        var sales = Sales(orders, ActivityAggregator.UtcRange(query.Current, timeZone)).ToList();

        var ordersByCustomer = sales
            .GroupBy(sale => sale.Order.CustomerId!, StringComparer.Ordinal)
            .Select(customer => customer.Count())
            .ToList();
        var customers = ordersByCustomer.Count;
        var returning = ordersByCustomer.Count(count => count >= 2);

        var options = sales
            .SelectMany(sale => sale.Order.Items!)
            .SelectMany(line => line.Choices.Select(choice => (choice.OptionLabel, choice.Label, line.Quantity)))
            .GroupBy(choice => choice.OptionLabel, StringComparer.OrdinalIgnoreCase)
            .Select(option =>
            {
                var total = option.Sum(choice => choice.Quantity);
                return new OptionPreference(
                    option.First().OptionLabel,
                    total,
                    [.. option
                        .GroupBy(choice => choice.Label, StringComparer.OrdinalIgnoreCase)
                        .Select(value => (Label: value.First().Label, Quantity: value.Sum(choice => choice.Quantity)))
                        .OrderByDescending(value => value.Quantity)
                        .ThenBy(value => value.Label, StringComparer.Ordinal)
                        .Select(value => new ChoicePreference(value.Label, value.Quantity, Share(value.Quantity, total)))]);
            })
            .OrderByDescending(option => option.Quantity)
            .ThenBy(option => option.Option, StringComparer.Ordinal)
            .ToList();

        // Moment où le client a commandé (à défaut, celui du paiement), en heure locale
        var moments = sales
            .Select(sale => TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(sale.Order.SubmittedAt ?? sale.PaidAt, DateTimeKind.Utc), timeZone))
            .ToList();

        return new PreferenceInsightsResponse(
            query.From,
            query.To,
            timeZone.Id,
            restaurantId,
            sales.Count,
            new CustomerLoyalty(
                customers,
                returning,
                customers == 0 ? null : Share(returning, customers),
                customers == 0 ? null : Math.Round((double)sales.Count / customers, 2, MidpointRounding.AwayFromZero)),
            options,
            [.. Week.Select(day =>
            {
                var count = moments.Count(moment => moment.DayOfWeek == day);
                return new WeekdayPreference(day.ToString().ToLowerInvariant(), count, Share(count, sales.Count));
            })],
            [.. Enumerable.Range(0, 24).Select(hour =>
            {
                var count = moments.Count(moment => moment.Hour == hour);
                return new HourPreference(hour, count, Share(count, sales.Count));
            })]);
    }

    /// <summary>Ventes de l'intervalle : commandes payées dans l'intervalle, jamais annulées, au détail connu.</summary>
    public static IEnumerable<(OrderActivity Order, DateTime PaidAt)> Sales(IEnumerable<OrderActivity> orders, UtcRange range) =>
        orders
            .Where(order => order.RestaurantId is not null
                && order.CustomerId is not null
                && order.Items is not null
                && !order.StatusDates.ContainsKey(OrderStatuses.Cancelled))
            .Select(order => (Order: order, Found: order.StatusDates.TryGetValue(OrderStatuses.Paid, out var paidAt), PaidAt: paidAt))
            .Where(sale => sale.Found && range.Contains(sale.PaidAt))
            .Select(sale => (sale.Order, sale.PaidAt));

    /// <summary>Part en %, 1 décimale (0 si le total est nul).</summary>
    private static double Share(int count, int total) =>
        total == 0 ? 0 : Math.Round(100.0 * count / total, 1, MidpointRounding.AwayFromZero);

    private static ProductAccumulator Product(Dictionary<string, ProductAccumulator> products, string productId)
    {
        if (!products.TryGetValue(productId, out var product))
        {
            product = new ProductAccumulator();
            products[productId] = product;
        }

        return product;
    }

    /// <summary>Compteurs d'un produit ; l'évolution est calculée à la fin.</summary>
    private sealed class ProductAccumulator
    {
        private DateTime _namedAt = DateTime.MinValue;

        public string Name { get; private set; } = string.Empty;

        public int Quantity { get; set; }

        public long RevenueCents { get; set; }

        public int Orders { get; set; }

        /// <summary>Commandes contenant le produit, par client.</summary>
        public Dictionary<string, int> Customers { get; } = new(StringComparer.Ordinal);

        public int PreviousQuantity { get; set; }

        /// <summary>Garde le nom de la commande la plus récente (le produit a pu être renommé).</summary>
        public void Rename(string name, DateTime at)
        {
            if (at >= _namedAt)
            {
                Name = name;
                _namedAt = at;
            }
        }

        public ProductInsight ToInsight(string productId) => new(
            productId,
            Name,
            Quantity,
            RevenueCents,
            Orders,
            Customers.Count,
            Customers.Values.Count(count => count >= 2),
            PreviousQuantity,
            PreviousQuantity == 0
                ? null
                : Math.Round(100.0 * (Quantity - PreviousQuantity) / PreviousQuantity, 1, MidpointRounding.AwayFromZero),
            PreviousQuantity == 0 ? "new"
                : Quantity > PreviousQuantity ? "up"
                : Quantity < PreviousQuantity ? "down"
                : "stable");
    }
}
