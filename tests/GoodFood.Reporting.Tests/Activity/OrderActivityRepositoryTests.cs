using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace GoodFood.Reporting.Tests.Activity;

public sealed class OrderActivityRepositoryTests
{
    private static readonly DateTime SubmittedAt = new(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ApplyingTheSameChangeTwiceGivesTheSameDocument()
    {
        await using var factory = new ReportingApiFactory { ConsumerEnabled = false };
        var repository = factory.Services.GetRequiredService<OrderActivityRepository>();
        var orderId = EventSamples.NewId();
        var placed = new OrderPlaced(
            orderId, "GF-1", "r-1", "GoodFood Lyon", "c-1", SubmittedAt, "EUR",
            new OrderTotals(2400, 300, 200, 227, 2500),
            [new OrderLine("p-burger", "Burger", 2, 1000, 2000)]);
        var paid = new OrderStatusChanged(orderId, "r-1", OrderStatuses.Paid, SubmittedAt.AddMinutes(5));

        await repository.ApplyAsync(placed, CancellationToken.None);
        await repository.ApplyAsync(paid, CancellationToken.None);
        var first = await ReadRawAsync(factory, orderId);
        await repository.ApplyAsync(placed, CancellationToken.None);
        await repository.ApplyAsync(paid, CancellationToken.None);
        var second = await ReadRawAsync(factory, orderId);

        first.Remove("updatedAt");
        second.Remove("updatedAt");
        Assert.Equal(first, second);
        Assert.Equal(2, second["activityDates"].AsBsonArray.Count);
    }

    [Fact]
    public async Task StoresFieldsInCamelCaseWithUtcDatesAndCentAmounts()
    {
        await using var factory = new ReportingApiFactory { ConsumerEnabled = false };
        var repository = factory.Services.GetRequiredService<OrderActivityRepository>();
        var orderId = EventSamples.NewId();
        const string paymentId = "0193a5b0-0000-7000-8000-0000000000aa";

        await repository.ApplyAsync(
            new PaymentStatusChanged(orderId, paymentId, PaymentStatuses.Accepted, 2500, "EUR", "stripe", SubmittedAt),
            CancellationToken.None);

        var document = await ReadRawAsync(factory, orderId);
        var payment = document["payments"][paymentId].AsBsonDocument;
        Assert.Equal(BsonType.Int64, payment["amountCents"].BsonType);
        Assert.Equal(SubmittedAt, payment["statusDates"]["accepted"].ToUniversalTime());
        Assert.False(document.Contains("restaurantId"));
    }

    private static Task<BsonDocument> ReadRawAsync(ReportingApiFactory factory, string orderId) =>
        factory.Database.Database
            .GetCollection<BsonDocument>("order_activity")
            .Find(Builders<BsonDocument>.Filter.Eq("_id", orderId))
            .FirstAsync();
}
