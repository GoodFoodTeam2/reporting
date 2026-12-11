using GoodFood.Reporting.Api.Data;
using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Activity;

/// <summary>
/// Accès à la collection <c>order_activity</c>.
/// </summary>
/// <remarks>
/// Chaque changement est appliqué par un <c>upsert</c> qui ne fait que fixer des valeurs
/// (<c>$set</c>, <c>$addToSet</c>), jamais d'incrément : appliquer deux fois le même
/// changement donne le même document, et l'ordre d'arrivée des événements n'a pas d'effet.
/// </remarks>
internal sealed class OrderActivityRepository(ReportingDatabase database, TimeProvider timeProvider)
{
    private static readonly UpdateDefinitionBuilder<OrderActivity> Update = Builders<OrderActivity>.Update;
    private static readonly UpdateOptions Upsert = new() { IsUpsert = true };

    private IMongoCollection<OrderActivity> Collection => database.OrderActivity;

    /// <summary>Applique un changement à la vue de sa commande (créée si besoin).</summary>
    public async Task ApplyAsync(ActivityChange change, CancellationToken cancellationToken)
    {
        var update = BuildUpdate(change, timeProvider.GetUtcNow().UtcDateTime);
        var filter = Builders<OrderActivity>.Filter.Eq(order => order.Id, change.OrderId);
        try
        {
            await Collection.UpdateOneAsync(filter, update, Upsert, cancellationToken);
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Deux upserts simultanés sur une commande encore inconnue : l'un des deux crée le
            // document, l'autre échoue sur la clé. Le document existe désormais : on rejoue.
            await Collection.UpdateOneAsync(filter, update, Upsert, cancellationToken);
        }
    }

    /// <summary>Récupère la vue d'une commande (ou <c>null</c> si inconnue).</summary>
    public async Task<OrderActivity?> FindAsync(string orderId, CancellationToken cancellationToken) =>
        await Collection.Find(order => order.Id == orderId).FirstOrDefaultAsync(cancellationToken);

    internal static UpdateDefinition<OrderActivity> BuildUpdate(ActivityChange change, DateTime now) =>
        change switch
        {
            OrderPlaced placed => Update.Combine(
                Update.Set(order => order.OrderNumber, placed.OrderNumber),
                Update.Set(order => order.RestaurantId, placed.RestaurantId),
                Update.Set(order => order.RestaurantName, placed.RestaurantName),
                Update.Set(order => order.CustomerId, placed.CustomerId),
                Update.Set(order => order.SubmittedAt, placed.SubmittedAt),
                Update.Set(order => order.Currency, placed.Currency),
                Update.Set(order => order.Totals, ToDocument(placed.Totals)),
                Update.Set(order => order.Items, [.. placed.Items.Select(ToDocument)]),
                Update.AddToSet(order => order.ActivityDates, placed.SubmittedAt),
                Update.Set(order => order.UpdatedAt, now)),

            OrderStatusChanged status => Update.Combine(
                Update.Set(order => order.RestaurantId, status.RestaurantId),
                Update.Set<DateTime>($"statusDates.{status.To}", status.ChangedAt),
                Update.AddToSet(order => order.ActivityDates, status.ChangedAt),
                Update.Set(order => order.UpdatedAt, now)),

            PaymentStatusChanged payment => Update.Combine(
                Update.Set<long>($"payments.{payment.PaymentId}.amountCents", payment.AmountCents),
                Update.Set<string>($"payments.{payment.PaymentId}.currency", payment.Currency),
                Update.Set<string>($"payments.{payment.PaymentId}.provider", payment.Provider),
                Update.Set<DateTime>($"payments.{payment.PaymentId}.statusDates.{payment.Status}", payment.At),
                Update.AddToSet(order => order.ActivityDates, payment.At),
                Update.Set(order => order.UpdatedAt, now)),

            DeliveryStatusChanged delivery => Update.Combine(
                Update.Set(order => order.RestaurantId, delivery.RestaurantId),
                Update.Set<string>("delivery.deliveryId", delivery.DeliveryId),
                Update.Set<DateTime>($"delivery.statusDates.{delivery.To}", delivery.ChangedAt),
                Update.AddToSet(order => order.ActivityDates, delivery.ChangedAt),
                Update.Set(order => order.UpdatedAt, now)),

            _ => throw new ArgumentOutOfRangeException(nameof(change), change.GetType().Name, "Changement inconnu"),
        };

    private static OrderTotalsDocument ToDocument(OrderTotals totals) => new()
    {
        ItemsTotalCents = totals.ItemsTotalCents,
        ShippingTotalCents = totals.ShippingTotalCents,
        DiscountTotalCents = totals.DiscountTotalCents,
        TaxTotalCents = totals.TaxTotalCents,
        GrandTotalCents = totals.GrandTotalCents,
    };

    private static OrderLineDocument ToDocument(OrderLine line) => new()
    {
        ProductId = line.ProductId,
        Name = line.Name,
        Quantity = line.Quantity,
        UnitPriceCents = line.UnitPriceCents,
        LineTotalCents = line.LineTotalCents,
        Choices = [.. line.Choices.Select(choice => new OrderLineChoiceDocument { OptionLabel = choice.OptionLabel, Label = choice.Label })],
    };
}
