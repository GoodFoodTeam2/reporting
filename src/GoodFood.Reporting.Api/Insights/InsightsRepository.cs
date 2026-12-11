using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Data;
using GoodFood.Reporting.Api.Statistics;
using MongoDB.Bson;
using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Insights;

/// <summary>Lecture des vues des commandes pour l'aide à la décision.</summary>
internal sealed class InsightsRepository(ReportingDatabase database)
{
    // Seuls les champs utiles aux indicateurs : ni paiements, ni livraison, ni dates d'activité
    private static readonly ProjectionDefinition<OrderActivity> SalesFields = Builders<OrderActivity>.Projection
        .Include(order => order.RestaurantId)
        .Include(order => order.CustomerId)
        .Include(order => order.SubmittedAt)
        .Include(order => order.Items)
        .Include(order => order.StatusDates);

    /// <summary>
    /// Commandes payées dans l'intervalle, pour un restaurant ou pour tous
    /// (<paramref name="restaurantId"/> nul). Le filtre sur <c>activityDates</c> (la date de
    /// paiement en fait partie) permet d'utiliser l'index <c>restaurantId</c> + <c>activityDates</c>.
    /// </summary>
    public async Task<List<OrderActivity>> FindPaidAsync(string? restaurantId, UtcRange range, CancellationToken cancellationToken)
    {
        var filter = Builders<OrderActivity>.Filter;
        var between = new BsonDocument { { "$gte", range.Start }, { "$lt", range.End } };
        FilterDefinition<OrderActivity> activeInRange = new BsonDocument("activityDates", new BsonDocument("$elemMatch", between));
        FilterDefinition<OrderActivity> paidInRange = new BsonDocument($"statusDates.{OrderStatuses.Paid}", between);
        var restaurant = restaurantId is null
            ? filter.Ne(order => order.RestaurantId, null)
            : filter.Eq(order => order.RestaurantId, restaurantId);

        return await database.OrderActivity
            .Find(filter.And(restaurant, activeInRange, paidInRange))
            .Project<OrderActivity>(SalesFields)
            .ToListAsync(cancellationToken);
    }
}
