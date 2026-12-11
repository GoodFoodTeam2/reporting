using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Insights;
using GoodFood.Reporting.Tests.Statistics;

namespace GoodFood.Reporting.Tests.Insights;

public sealed class InsightsAggregatorTests
{
    private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

    // Du 16 au 18 novembre 2026, comparé au 13-15 novembre
    private static readonly InsightsQuery ThreeDays = new(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 18), Limit: 20);

    [Fact]
    public void RanksProductsByQuantitySold()
    {
        var orders = new[]
        {
            Sale("o-1", "c-1", Utc(16, 11), Line("p-burger", "Burger", 2, 1000), Line("p-fries", "Frites", 1, 400)),
            Sale("o-2", "c-2", Utc(17, 12), Line("p-fries", "Frites", 3, 400)),
        };

        var result = InsightsAggregator.Products(orders, ThreeDays, Paris, "r-1");

        Assert.Equal(2, result.Orders);
        Assert.Equal(["p-fries", "p-burger"], result.Products.Select(product => product.ProductId));
        var fries = result.Products[0];
        Assert.Equal(("Frites", 4, 1600L, 2, 2), (fries.Name, fries.Quantity, fries.RevenueCents, fries.Orders, fries.Customers));
        Assert.Equal("r-1", result.RestaurantId);
        Assert.Equal(new DateOnly(2026, 11, 13), result.PreviousFrom);
    }

    [Fact]
    public void ComputesTheTrendAgainstThePreviousPeriod()
    {
        var orders = new[]
        {
            Sale("o-1", "c-1", Utc(14, 12), Line("p-burger", "Burger", 4, 1000), Line("p-salad", "Salade", 2, 800), Line("p-soda", "Soda", 1, 300)),
            Sale("o-2", "c-1", Utc(16, 12), Line("p-burger", "Burger", 5, 1000), Line("p-salad", "Salade", 1, 800), Line("p-soda", "Soda", 1, 300), Line("p-wrap", "Wrap", 1, 700)),
        };

        var products = InsightsAggregator.Products(orders, ThreeDays, Paris, null).Products.ToDictionary(product => product.ProductId);

        Assert.Equal((4, 25.0, "up"), (products["p-burger"].PreviousQuantity, products["p-burger"].QuantityChangePercent, products["p-burger"].Trend));
        Assert.Equal((-50.0, "down"), (products["p-salad"].QuantityChangePercent, products["p-salad"].Trend));
        Assert.Equal((0.0, "stable"), (products["p-soda"].QuantityChangePercent, products["p-soda"].Trend));
        Assert.Equal((0, (double?)null, "new"), (products["p-wrap"].PreviousQuantity, products["p-wrap"].QuantityChangePercent, products["p-wrap"].Trend));
    }

    [Fact]
    public void KeepsProductsNoLongerSoldAtTheEnd()
    {
        var orders = new[]
        {
            Sale("o-1", "c-1", Utc(14, 12), Line("p-old", "Ancien", 3, 500)),
            Sale("o-2", "c-1", Utc(16, 12), Line("p-burger", "Burger", 1, 1000)),
        };

        var products = InsightsAggregator.Products(orders, ThreeDays, Paris, null).Products;

        Assert.Equal(["p-burger", "p-old"], products.Select(product => product.ProductId));
        Assert.Equal((0, 3, -100.0, "down"), (products[1].Quantity, products[1].PreviousQuantity, products[1].QuantityChangePercent, products[1].Trend));
    }

    [Fact]
    public void CountsRepeatCustomersAndOrdersOncePerProduct()
    {
        var orders = new[]
        {
            // Deux lignes du même produit (choix différents) dans une même commande
            Sale("o-1", "c-1", Utc(16, 12), Line("p-burger", "Burger", 1, 1000, ("Cuisson", "Saignante")), Line("p-burger", "Burger", 1, 1000, ("Cuisson", "À point"))),
            Sale("o-2", "c-1", Utc(17, 12), Line("p-burger", "Burger", 1, 1000)),
            Sale("o-3", "c-2", Utc(18, 12), Line("p-burger", "Burger", 1, 1000)),
        };

        var burger = Assert.Single(InsightsAggregator.Products(orders, ThreeDays, Paris, null).Products);

        Assert.Equal((4, 3, 2, 1), (burger.Quantity, burger.Orders, burger.Customers, burger.RepeatCustomers));
    }

    [Fact]
    public void IgnoresUnpaidCancelledAndIncompleteOrders()
    {
        var orders = new[]
        {
            Order("o-unpaid", "c-1", Utc(16, 12), Line("p-1", "Burger", 1, 1000)),
            Sale("o-cancelled", "c-1", Utc(16, 12), Line("p-1", "Burger", 1, 1000)).Status(OrderStatuses.Cancelled, Utc(16, 13)),
            new OrderActivity { Id = "o-no-detail", RestaurantId = "r-1" }.Paid(Utc(16, 12)),
            Sale("o-later", "c-1", Utc(19, 12), Line("p-1", "Burger", 1, 1000)),
        };

        var result = InsightsAggregator.Products(orders, ThreeDays, Paris, null);

        Assert.Equal(0, result.Orders);
        Assert.Empty(result.Products);
    }

    [Fact]
    public void UsesTheLocalDayOfPayment()
    {
        // 23:30 UTC le 15 = 00:30 à Paris le 16 : vente de la période, pas de la précédente
        var order = Sale("o-1", "c-1", Utc(15, 23, 30), Line("p-1", "Burger", 1, 1000));

        var product = Assert.Single(InsightsAggregator.Products([order], ThreeDays, Paris, null).Products);

        Assert.Equal((1, 0), (product.Quantity, product.PreviousQuantity));
    }

    [Fact]
    public void KeepsTheMostRecentProductNameAndAppliesTheLimit()
    {
        var orders = new[]
        {
            Sale("o-1", "c-1", Utc(17, 12), Line("p-1", "Burger maison", 1, 1000), Line("p-2", "Frites", 3, 400)),
            Sale("o-2", "c-1", Utc(16, 12), Line("p-1", "Burger", 1, 1000)),
        };

        var products = InsightsAggregator.Products(orders, ThreeDays with { Limit = 1 }, Paris, null).Products;

        Assert.Equal(["p-2"], products.Select(product => product.ProductId));
        Assert.Equal("Burger maison", InsightsAggregator.Products(orders, ThreeDays, Paris, null).Products[1].Name);
    }

    [Fact]
    public void MeasuresCustomerLoyalty()
    {
        var orders = new[]
        {
            Sale("o-1", "c-1", Utc(16, 12), Line("p-1", "Burger", 1, 1000)),
            Sale("o-2", "c-1", Utc(17, 12), Line("p-1", "Burger", 1, 1000)),
            Sale("o-3", "c-2", Utc(17, 13), Line("p-1", "Burger", 1, 1000)),
            Sale("o-4", "c-3", Utc(18, 13), Line("p-1", "Burger", 1, 1000)),
        };

        var customers = InsightsAggregator.Preferences(orders, ThreeDays, Paris, null).Customers;

        Assert.Equal(new CustomerLoyalty(Total: 3, Returning: 1, ReturningRatePercent: 33.3, AverageOrdersPerCustomer: 1.33), customers);
    }

    [Fact]
    public void RanksTheChoicesOfEachOption()
    {
        var orders = new[]
        {
            Sale("o-1", "c-1", Utc(16, 12),
                Line("p-burger", "Burger", 2, 1000, ("Cuisson", "À point"), ("Sauce", "Barbecue")),
                Line("p-steak", "Steak", 1, 1500, ("cuisson", "Saignante"))),
            Sale("o-2", "c-2", Utc(17, 12), Line("p-burger", "Burger", 1, 1000, ("Cuisson", "à point"))),
        };

        var options = InsightsAggregator.Preferences(orders, ThreeDays, Paris, null).Options;

        Assert.Equal(["Cuisson", "Sauce"], options.Select(option => option.Option));
        var cooking = options[0];
        Assert.Equal(4, cooking.Quantity);
        Assert.Equal(
            [new ChoicePreference("À point", 3, 75), new ChoicePreference("Saignante", 1, 25)],
            cooking.Choices);
    }

    [Fact]
    public void SplitsOrdersByLocalWeekdayAndHour()
    {
        var orders = new[]
        {
            // Lundi 16 novembre, 12:15 et 12:40 à Paris
            Sale("o-1", "c-1", Utc(16, 11, 15), Line("p-1", "Burger", 1, 1000)),
            Sale("o-2", "c-2", Utc(16, 11, 40), Line("p-1", "Burger", 1, 1000)),
            // Mardi 17 novembre, 19:30 à Paris
            Sale("o-3", "c-3", Utc(17, 18, 30), Line("p-1", "Burger", 1, 1000)),
        };

        var preferences = InsightsAggregator.Preferences(orders, ThreeDays, Paris, null);

        Assert.Equal(7, preferences.Weekdays.Count);
        Assert.Equal(new WeekdayPreference("monday", 2, 66.7), preferences.Weekdays[0]);
        Assert.Equal(new WeekdayPreference("tuesday", 1, 33.3), preferences.Weekdays[1]);
        Assert.Equal("sunday", preferences.Weekdays[6].Day);
        Assert.Equal(24, preferences.Hours.Count);
        Assert.Equal(new HourPreference(12, 2, 66.7), preferences.Hours[12]);
        Assert.Equal(new HourPreference(19, 1, 33.3), preferences.Hours[19]);
    }

    [Fact]
    public void ReturnsEmptyPreferencesWithoutSales()
    {
        var preferences = InsightsAggregator.Preferences([], ThreeDays, Paris, "r-1");

        Assert.Equal(0, preferences.Orders);
        Assert.Equal(new CustomerLoyalty(0, 0, null, null), preferences.Customers);
        Assert.Empty(preferences.Options);
        Assert.All(preferences.Weekdays, day => Assert.Equal((0, 0.0), (day.Orders, day.SharePercent)));
        Assert.All(preferences.Hours, hour => Assert.Equal(0, hour.Orders));
    }

    private static DateTime Utc(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, DateTimeKind.Utc);

    /// <summary>Commande passée puis payée une minute plus tard.</summary>
    private static OrderActivity Sale(string id, string customerId, DateTime submittedAt, params OrderLineDocument[] lines) =>
        Order(id, customerId, submittedAt, lines).Paid(submittedAt.AddMinutes(1));

    private static OrderActivity Order(string id, string customerId, DateTime submittedAt, params OrderLineDocument[] lines) => new()
    {
        Id = id,
        RestaurantId = "r-1",
        CustomerId = customerId,
        SubmittedAt = submittedAt,
        Items = [.. lines],
    };

    private static OrderLineDocument Line(string productId, string name, int quantity, long unitPriceCents, params (string Option, string Label)[] choices) => new()
    {
        ProductId = productId,
        Name = name,
        Quantity = quantity,
        UnitPriceCents = unitPriceCents,
        LineTotalCents = quantity * unitPriceCents,
        Choices = [.. choices.Select(choice => new OrderLineChoiceDocument { OptionLabel = choice.Option, Label = choice.Label })],
    };
}
