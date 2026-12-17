using GoodFood.Reporting.Api.Activity;

namespace GoodFood.Reporting.Api.Statistics;

/// <summary>
/// Calcul des statistiques à partir des vues des commandes. Fonctions pures : mêmes entrées,
/// même résultat, sans accès à la base ni à l'horloge.
/// </summary>
/// <remarks>
/// Chaque fait est compté à sa propre date : une commande passée le 30 et livrée le 1er compte
/// dans les commandes passées du 30 et dans les livraisons du 1er. Les commandes dont le
/// restaurant n'est pas encore connu (événements de la Commande pas encore reçus) sont ignorées.
/// </remarks>
internal static class ActivityAggregator
{
    /// <summary>Totaux et découpage dans le temps.</summary>
    public static ActivityStatisticsResponse Aggregate(
        IEnumerable<OrderActivity> orders,
        StatisticsQuery query,
        TimeZoneInfo timeZone,
        string? restaurantId)
    {
        var range = UtcRange(query, timeZone);
        var periods = Periods(query).ToList();
        var buckets = periods.ToDictionary(period => period.Start, _ => new MetricsAccumulator());

        foreach (var order in orders.Where(order => order.RestaurantId is not null))
        {
            Collect(order, instant => range.Contains(instant)
                ? buckets[PeriodStart(LocalDate(instant, timeZone), query)]
                : null);
        }

        var totals = new MetricsAccumulator();
        foreach (var bucket in buckets.Values)
        {
            totals.Add(bucket);
        }

        return new ActivityStatisticsResponse(
            query.From,
            query.To,
            query.Granularity.ToString().ToLowerInvariant(),
            timeZone.Id,
            restaurantId,
            new ActivityTotals(totals.Orders(), totals.Payments(), totals.Deliveries()),
            [.. periods.Select(period =>
            {
                var bucket = buckets[period.Start];
                return new PeriodStatistics(period.Start, period.End, bucket.Orders(), bucket.Payments(), bucket.Deliveries());
            })]);
    }

    /// <summary>Totaux par restaurant, du plus gros chiffre d'affaires au plus petit.</summary>
    public static RestaurantStatisticsResponse ByRestaurant(
        IEnumerable<OrderActivity> orders,
        StatisticsQuery query,
        TimeZoneInfo timeZone)
    {
        var range = UtcRange(query, timeZone);
        var restaurants = new Dictionary<string, (string? Name, MetricsAccumulator Metrics)>(StringComparer.Ordinal);

        foreach (var order in orders)
        {
            if (order.RestaurantId is not { } restaurantId)
            {
                continue;
            }

            if (!restaurants.TryGetValue(restaurantId, out var entry))
            {
                entry = (order.RestaurantName, new MetricsAccumulator());
            }

            restaurants[restaurantId] = (entry.Name ?? order.RestaurantName, entry.Metrics);
            Collect(order, instant => range.Contains(instant) ? entry.Metrics : null);
        }

        return new RestaurantStatisticsResponse(
            query.From,
            query.To,
            timeZone.Id,
            [.. restaurants
                .Where(restaurant => restaurant.Value.Metrics.HasActivity)
                .Select(restaurant => new RestaurantStatistics(
                    restaurant.Key,
                    restaurant.Value.Name,
                    restaurant.Value.Metrics.Orders(),
                    restaurant.Value.Metrics.Payments(),
                    restaurant.Value.Metrics.Deliveries()))
                .OrderByDescending(restaurant => restaurant.Payments.NetRevenueCents)
                .ThenBy(restaurant => restaurant.RestaurantId, StringComparer.Ordinal)]);
    }

    /// <summary>Instants UTC couverts par la demande : de minuit du premier jour à minuit du lendemain du dernier.</summary>
    public static UtcRange UtcRange(StatisticsQuery query, TimeZoneInfo timeZone) => new(
        LocalMidnightToUtc(query.From, timeZone),
        LocalMidnightToUtc(query.To.AddDays(1), timeZone));

    /// <summary>Périodes du découpage, tronquées aux bornes de la demande.</summary>
    public static IEnumerable<(DateOnly Start, DateOnly End)> Periods(StatisticsQuery query)
    {
        for (var natural = PeriodStart(query.From, query); natural <= query.To; natural = NextPeriodStart(natural, query))
        {
            var start = natural < query.From ? query.From : natural;
            var end = NextPeriodStart(natural, query).AddDays(-1);
            yield return (start, end > query.To ? query.To : end);
        }
    }

    private static DateOnly PeriodStart(DateOnly date, StatisticsQuery query)
    {
        var natural = query.Granularity switch
        {
            Granularity.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)), // lundi
            Granularity.Month => new DateOnly(date.Year, date.Month, 1),
            _ => date,
        };
        // Les clés des périodes du bord sont tronquées comme dans Periods
        return natural < query.From ? query.From : natural;
    }

    private static DateOnly NextPeriodStart(DateOnly start, StatisticsQuery query)
    {
        var natural = query.Granularity switch
        {
            Granularity.Week => start.AddDays(-(((int)start.DayOfWeek + 6) % 7)).AddDays(7),
            Granularity.Month => new DateOnly(start.Year, start.Month, 1).AddMonths(1),
            _ => start.AddDays(1),
        };
        return natural;
    }

    private static DateOnly LocalDate(DateTime utc, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone));

    private static DateTime LocalMidnightToUtc(DateOnly date, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), timeZone);

    /// <summary>Ajoute les faits d'une commande à l'accumulateur de leur date (ou les ignore si <c>null</c>).</summary>
    private static void Collect(OrderActivity order, Func<DateTime, MetricsAccumulator?> target)
    {
        if (order.SubmittedAt is { } submittedAt && target(submittedAt) is { } placed)
        {
            placed.Placed++;
        }

        if (order.StatusDates.TryGetValue(OrderStatuses.Paid, out var paidAt) && target(paidAt) is { } paid)
        {
            paid.Paid++;
            if (order.Totals is { } totals)
            {
                paid.BasketCount++;
                paid.BasketSumCents += totals.GrandTotalCents;
            }
        }

        if (order.StatusDates.TryGetValue(OrderStatuses.Cancelled, out var cancelledAt) && target(cancelledAt) is { } cancelled)
        {
            cancelled.Cancelled++;
        }

        if (order.StatusDates.TryGetValue(OrderStatuses.Completed, out var completedAt) && target(completedAt) is { } completed)
        {
            completed.Completed++;
        }

        foreach (var payment in order.Payments.Values)
        {
            if (payment.StatusDates.TryGetValue(PaymentStatuses.Accepted, out var acceptedAt) && target(acceptedAt) is { } accepted)
            {
                accepted.PaymentsAccepted++;
                accepted.AcceptedAmountCents += payment.AmountCents;
            }

            if (payment.StatusDates.TryGetValue(PaymentStatuses.Refused, out var refusedAt) && target(refusedAt) is { } refused)
            {
                refused.PaymentsRefused++;
            }

            if (payment.StatusDates.TryGetValue(PaymentStatuses.Refunded, out var refundedAt) && target(refundedAt) is { } refunded)
            {
                refunded.PaymentsRefunded++;
                refunded.RefundedAmountCents += payment.AmountCents;
            }
        }

        if (order.Delivery is not { } delivery)
        {
            return;
        }

        if (delivery.StatusDates.TryGetValue(DeliveryStatuses.Delivered, out var deliveredAt) && target(deliveredAt) is { } delivered)
        {
            delivered.Delivered++;
            if (delivery.StatusDates.TryGetValue(DeliveryStatuses.InDelivery, out var departedAt) && departedAt <= deliveredAt)
            {
                delivered.DeliveryDurationCount++;
                delivered.DeliveryMinutesSum += (deliveredAt - departedAt).TotalMinutes;
            }
        }

        if (delivery.StatusDates.TryGetValue(DeliveryStatuses.Failed, out var failedAt) && target(failedAt) is { } failed)
        {
            failed.DeliveriesFailed++;
        }

        if (delivery.StatusDates.TryGetValue(DeliveryStatuses.Cancelled, out var deliveryCancelledAt) && target(deliveryCancelledAt) is { } deliveryCancelled)
        {
            deliveryCancelled.DeliveriesCancelled++;
        }
    }

    /// <summary>Compteurs et sommes d'une période ; les moyennes sont calculées à la fin.</summary>
    private sealed class MetricsAccumulator
    {
        public int Placed { get; set; }

        public int Paid { get; set; }

        public int Cancelled { get; set; }

        public int Completed { get; set; }

        public int BasketCount { get; set; }

        public long BasketSumCents { get; set; }

        public int PaymentsAccepted { get; set; }

        public long AcceptedAmountCents { get; set; }

        public int PaymentsRefused { get; set; }

        public int PaymentsRefunded { get; set; }

        public long RefundedAmountCents { get; set; }

        public int Delivered { get; set; }

        public int DeliveriesFailed { get; set; }

        public int DeliveriesCancelled { get; set; }

        public int DeliveryDurationCount { get; set; }

        public double DeliveryMinutesSum { get; set; }

        public bool HasActivity =>
            Placed + Paid + Cancelled + Completed + PaymentsAccepted + PaymentsRefused + PaymentsRefunded
            + Delivered + DeliveriesFailed + DeliveriesCancelled > 0;

        public void Add(MetricsAccumulator other)
        {
            Placed += other.Placed;
            Paid += other.Paid;
            Cancelled += other.Cancelled;
            Completed += other.Completed;
            BasketCount += other.BasketCount;
            BasketSumCents += other.BasketSumCents;
            PaymentsAccepted += other.PaymentsAccepted;
            AcceptedAmountCents += other.AcceptedAmountCents;
            PaymentsRefused += other.PaymentsRefused;
            PaymentsRefunded += other.PaymentsRefunded;
            RefundedAmountCents += other.RefundedAmountCents;
            Delivered += other.Delivered;
            DeliveriesFailed += other.DeliveriesFailed;
            DeliveriesCancelled += other.DeliveriesCancelled;
            DeliveryDurationCount += other.DeliveryDurationCount;
            DeliveryMinutesSum += other.DeliveryMinutesSum;
        }

        public OrderMetrics Orders() => new(
            Placed,
            Paid,
            Cancelled,
            Completed,
            BasketCount == 0 ? null : (long)Math.Round((double)BasketSumCents / BasketCount, MidpointRounding.AwayFromZero));

        public PaymentMetrics Payments() => new(
            PaymentsAccepted,
            AcceptedAmountCents,
            PaymentsRefused,
            PaymentsRefunded,
            RefundedAmountCents,
            AcceptedAmountCents - RefundedAmountCents);

        public DeliveryMetrics Deliveries() => new(
            Delivered,
            DeliveriesFailed,
            DeliveriesCancelled,
            DeliveryDurationCount == 0 ? null : Math.Round(DeliveryMinutesSum / DeliveryDurationCount, 1, MidpointRounding.AwayFromZero));
    }
}

/// <summary>Intervalle d'instants UTC [début, fin[.</summary>
internal readonly record struct UtcRange(DateTime Start, DateTime End)
{
    public bool Contains(DateTime instant) => instant >= Start && instant < End;
}
