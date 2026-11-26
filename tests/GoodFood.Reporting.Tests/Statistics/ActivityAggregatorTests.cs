using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Statistics;

namespace GoodFood.Reporting.Tests.Statistics;

public sealed class ActivityAggregatorTests
{
    private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

    private static readonly StatisticsQuery ThreeDays =
        new(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 18), Granularity.Day);

    [Fact]
    public void ComputesOrderPaymentAndDeliveryMetrics()
    {
        var orders = new[]
        {
            Order("o-1", "r-1", submittedAt: Utc(16, 10), grandTotal: 2500)
                .Paid(Utc(16, 10, 5))
                .Payment("p-1", 2500, accepted: Utc(16, 10, 5))
                .Delivery(departedAt: Utc(16, 10, 30), deliveredAt: Utc(16, 11, 0)),
            Order("o-2", "r-1", submittedAt: Utc(16, 12), grandTotal: 1000)
                .Paid(Utc(16, 12, 1))
                .Payment("p-2", 1000, refused: Utc(16, 12, 0))
                .Payment("p-3", 1000, accepted: Utc(16, 12, 1), refunded: Utc(16, 13))
                .Status(OrderStatuses.Cancelled, Utc(16, 13))
                .Delivery(departedAt: Utc(16, 12, 30), deliveredAt: Utc(16, 13, 15)),
        };

        var totals = ActivityAggregator.Aggregate(orders, ThreeDays, Paris, "r-1").Totals;

        Assert.Equal(new OrderMetrics(Placed: 2, Paid: 2, Cancelled: 1, Completed: 0, AverageBasketCents: 1750), totals.Orders);
        Assert.Equal(
            new PaymentMetrics(Accepted: 2, AcceptedAmountCents: 3500, Refused: 1, Refunded: 1, RefundedAmountCents: 1000, NetRevenueCents: 2500),
            totals.Payments);
        Assert.Equal(new DeliveryMetrics(Delivered: 2, Failed: 0, Cancelled: 0, AverageDeliveryMinutes: 37.5), totals.Deliveries);
    }

    [Fact]
    public void ListsEveryDayEvenWithoutActivity()
    {
        var result = ActivityAggregator.Aggregate([Order("o-1", "r-1", Utc(17, 10), 2500)], ThreeDays, Paris, null);

        Assert.Equal(
            [new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 17), new DateOnly(2026, 11, 18)],
            result.Periods.Select(period => period.Start));
        Assert.Equal([0, 1, 0], result.Periods.Select(period => period.Orders.Placed));
        Assert.All(result.Periods, period => Assert.Equal(period.Start, period.End));
        Assert.Equal("day", result.Period);
        Assert.Equal("Europe/Paris", result.TimeZone);
        Assert.Null(result.RestaurantId);
    }

    [Fact]
    public void CountsEachFactOnItsOwnDay()
    {
        var order = Order("o-1", "r-1", Utc(16, 22), 2500)
            .Paid(Utc(16, 22, 1))
            .Delivery(departedAt: Utc(17, 9), deliveredAt: Utc(17, 9, 20));

        var periods = ActivityAggregator.Aggregate([order], ThreeDays, Paris, null).Periods;

        Assert.Equal(1, periods[0].Orders.Placed);
        Assert.Equal(0, periods[0].Deliveries.Delivered);
        Assert.Equal(1, periods[1].Deliveries.Delivered);
        Assert.Equal(20, periods[1].Deliveries.AverageDeliveryMinutes);
    }

    [Fact]
    public void UsesLocalDaysOfTheConfiguredTimeZone()
    {
        // 23:30 UTC le 16 = 00:30 à Paris le 17 (heure d'hiver, UTC+1)
        var order = Order("o-1", "r-1", Utc(16, 23, 30), 2500);

        var periods = ActivityAggregator.Aggregate([order], ThreeDays, Paris, null).Periods;

        Assert.Equal([0, 1, 0], periods.Select(period => period.Orders.Placed));
    }

    [Fact]
    public void IgnoresFactsOutsideTheRequestedDays()
    {
        // 22:59 UTC le 15 = 23:59 à Paris le 15 ; 23:00 UTC le 18 = minuit à Paris le 19
        var before = Order("o-1", "r-1", Utc(15, 22, 59), 2500).Paid(Utc(16, 8));
        var after = Order("o-2", "r-1", Utc(18, 23, 0), 2500);

        var totals = ActivityAggregator.Aggregate([before, after], ThreeDays, Paris, null).Totals;

        Assert.Equal(0, totals.Orders.Placed);
        Assert.Equal(1, totals.Orders.Paid);
    }

    [Fact]
    public void IgnoresOrdersWhoseRestaurantIsUnknown()
    {
        var orphanPayment = new OrderActivity { Id = "o-1" }.Payment("p-1", 2500, accepted: Utc(16, 10));

        var totals = ActivityAggregator.Aggregate([orphanPayment], ThreeDays, Paris, null).Totals;

        Assert.Equal(0, totals.Payments.Accepted);
    }

    [Fact]
    public void LeavesAveragesEmptyWithoutData()
    {
        var totals = ActivityAggregator.Aggregate([], ThreeDays, Paris, null).Totals;

        Assert.Null(totals.Orders.AverageBasketCents);
        Assert.Null(totals.Deliveries.AverageDeliveryMinutes);
    }

    [Fact]
    public void GroupsByIsoWeekAndTruncatesEdgeWeeks()
    {
        // Du mercredi 4 au mardi 17 novembre 2026
        var query = new StatisticsQuery(new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 17), Granularity.Week);
        var orders = new[]
        {
            Order("o-1", "r-1", Utc(4, 10), 1000),
            Order("o-2", "r-1", Utc(8, 10), 1000), // dimanche : même semaine que le 4
            Order("o-3", "r-1", Utc(9, 10), 1000), // lundi : semaine suivante
            Order("o-4", "r-1", Utc(17, 10), 1000),
        };

        var periods = ActivityAggregator.Aggregate(orders, query, Paris, null).Periods;

        Assert.Equal(
            [
                (new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 8)),
                (new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 15)),
                (new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 17)),
            ],
            periods.Select(period => (period.Start, period.End)));
        Assert.Equal([2, 1, 1], periods.Select(period => period.Orders.Placed));
        Assert.Equal("week", ActivityAggregator.Aggregate(orders, query, Paris, null).Period);
    }

    [Fact]
    public void GroupsByCalendarMonth()
    {
        var query = new StatisticsQuery(new DateOnly(2026, 10, 15), new DateOnly(2026, 12, 10), Granularity.Month);
        var orders = new[]
        {
            Order("o-1", "r-1", new DateTime(2026, 10, 31, 22, 30, 0, DateTimeKind.Utc), 1000), // 23:30 le 31/10 à Paris
            Order("o-2", "r-1", new DateTime(2026, 10, 31, 23, 30, 0, DateTimeKind.Utc), 1000), // 00:30 le 01/11 à Paris
        };

        var periods = ActivityAggregator.Aggregate(orders, query, Paris, null).Periods;

        Assert.Equal(
            [
                (new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 31)),
                (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)),
                (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 10)),
            ],
            periods.Select(period => (period.Start, period.End)));
        Assert.Equal([1, 1, 0], periods.Select(period => period.Orders.Placed));
    }

    [Fact]
    public void TotalsEachRestaurantSortedByRevenue()
    {
        var orders = new[]
        {
            Order("o-1", "r-small", Utc(16, 10), 1000, "Petit").Payment("p-1", 1000, accepted: Utc(16, 10)),
            Order("o-2", "r-big", Utc(16, 10), 3000, "Grand").Payment("p-2", 3000, accepted: Utc(16, 10)),
            Order("o-3", "r-big", Utc(17, 10), 2000, restaurantName: null).Payment("p-3", 2000, accepted: Utc(17, 10)),
            Order("o-4", "r-quiet", Utc(1, 10), 2000, "Hors période"),
        };

        var result = ActivityAggregator.ByRestaurant(orders, ThreeDays, Paris);

        Assert.Equal(["r-big", "r-small"], result.Restaurants.Select(restaurant => restaurant.RestaurantId));
        Assert.Equal("Grand", result.Restaurants[0].RestaurantName);
        Assert.Equal(5000, result.Restaurants[0].Payments.NetRevenueCents);
        Assert.Equal(2, result.Restaurants[0].Orders.Placed);
        Assert.Equal(new DateOnly(2026, 11, 16), result.From);
    }

    private static DateTime Utc(int day, int hour, int minute = 0) =>
        new(2026, 11, day, hour, minute, 0, DateTimeKind.Utc);

    private static OrderActivity Order(string id, string restaurantId, DateTime submittedAt, long grandTotal, string? restaurantName = "GoodFood") => new()
    {
        Id = id,
        RestaurantId = restaurantId,
        RestaurantName = restaurantName,
        SubmittedAt = submittedAt,
        Totals = new OrderTotalsDocument { GrandTotalCents = grandTotal },
    };
}

/// <summary>Construction des vues de test.</summary>
internal static class OrderActivityTestExtensions
{
    public static OrderActivity Paid(this OrderActivity order, DateTime at) => order.Status(OrderStatuses.Paid, at);

    public static OrderActivity Status(this OrderActivity order, string status, DateTime at)
    {
        order.StatusDates[status] = at;
        return order;
    }

    public static OrderActivity Payment(
        this OrderActivity order,
        string paymentId,
        long amountCents,
        DateTime? accepted = null,
        DateTime? refused = null,
        DateTime? refunded = null)
    {
        var payment = new PaymentActivity { AmountCents = amountCents, Currency = "EUR", Provider = "stripe" };
        if (accepted is { } acceptedAt)
        {
            payment.StatusDates[PaymentStatuses.Accepted] = acceptedAt;
        }

        if (refused is { } refusedAt)
        {
            payment.StatusDates[PaymentStatuses.Refused] = refusedAt;
        }

        if (refunded is { } refundedAt)
        {
            payment.StatusDates[PaymentStatuses.Refunded] = refundedAt;
        }

        order.Payments[paymentId] = payment;
        return order;
    }

    public static OrderActivity Delivery(this OrderActivity order, DateTime departedAt, DateTime deliveredAt)
    {
        order.Delivery = new DeliveryActivity
        {
            DeliveryId = $"d-{order.Id}",
            StatusDates =
            {
                [DeliveryStatuses.InDelivery] = departedAt,
                [DeliveryStatuses.Delivered] = deliveredAt,
            },
        };
        return order;
    }
}
