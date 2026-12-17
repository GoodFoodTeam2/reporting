using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Data;
using MongoDB.Bson;
using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Statistics;

/// <summary>Lecture des vues des commandes pour les statistiques.</summary>
internal sealed class StatisticsRepository(ReportingDatabase database)
{
    private static readonly ProjectionDefinition<OrderActivity> WithoutItems =
        Builders<OrderActivity>.Projection.Exclude(order => order.Items);

    /// <summary>
    /// Commandes ayant au moins une activité dans l'intervalle, pour un restaurant ou pour tous
    /// (<paramref name="restaurantId"/> nul). Les commandes sans restaurant connu sont exclues.
    /// </summary>
    public async Task<List<OrderActivity>> FindActiveAsync(string? restaurantId, UtcRange range, CancellationToken cancellationToken)
    {
        var filter = Builders<OrderActivity>.Filter;
        // Au moins une date du tableau dans [début, fin[ (une seule et même date)
        FilterDefinition<OrderActivity> activeInRange = new BsonDocument(
            "activityDates",
            new BsonDocument("$elemMatch", new BsonDocument { { "$gte", range.Start }, { "$lt", range.End } }));
        var restaurant = restaurantId is null
            ? filter.Ne(order => order.RestaurantId, null)
            : filter.Eq(order => order.RestaurantId, restaurantId);

        return await database.OrderActivity
            .Find(filter.And(restaurant, activeInRange))
            .Project<OrderActivity>(WithoutItems)
            .ToListAsync(cancellationToken);
    }
}
