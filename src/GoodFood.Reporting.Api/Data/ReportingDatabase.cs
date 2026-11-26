using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Events;
using MongoDB.Bson;
using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Data;

/// <summary>
/// Base MongoDB dédiée au Reporting : collections et index.
/// </summary>
internal sealed class ReportingDatabase(IMongoDatabase database)
{
    public const string OrderActivityCollection = "order_activity";
    public const string ProcessedEventsCollection = "processed_events";

    /// <summary>Durée de conservation des identifiants d'événements déjà traités.</summary>
    public static readonly TimeSpan ProcessedEventsRetention = TimeSpan.FromDays(30);

    public IMongoDatabase Database { get; } = database;

    public IMongoCollection<OrderActivity> OrderActivity =>
        Database.GetCollection<OrderActivity>(OrderActivityCollection);

    public IMongoCollection<ProcessedEvent> ProcessedEvents =>
        Database.GetCollection<ProcessedEvent>(ProcessedEventsCollection);

    /// <summary>Vérifie que la base répond (route de santé).</summary>
    public Task PingAsync(CancellationToken cancellationToken) =>
        Database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: cancellationToken);

    /// <summary>Crée les index (sans effet s'ils existent déjà).</summary>
    public async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        var activityKeys = Builders<OrderActivity>.IndexKeys;
        await OrderActivity.Indexes.CreateManyAsync(
            [
                // Statistiques d'un restaurant sur une période
                new CreateIndexModel<OrderActivity>(
                    activityKeys.Ascending(order => order.RestaurantId).Ascending(order => order.ActivityDates),
                    new CreateIndexOptions { Name = "restaurantId_activityDates" }),
                // Statistiques de tous les restaurants sur une période (administrateur)
                new CreateIndexModel<OrderActivity>(
                    activityKeys.Ascending(order => order.ActivityDates),
                    new CreateIndexOptions { Name = "activityDates" }),
            ],
            cancellationToken);

        await ProcessedEvents.Indexes.CreateOneAsync(
            new CreateIndexModel<ProcessedEvent>(
                Builders<ProcessedEvent>.IndexKeys.Ascending(processed => processed.ProcessedAt),
                new CreateIndexOptions { Name = "processedAt_ttl", ExpireAfter = ProcessedEventsRetention }),
            cancellationToken: cancellationToken);
    }
}
