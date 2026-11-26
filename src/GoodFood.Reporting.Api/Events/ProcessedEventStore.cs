using GoodFood.Reporting.Api.Data;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Events;

/// <summary>Événement déjà traité (collection <c>processed_events</c>, conservé 30 jours).</summary>
[BsonIgnoreExtraElements]
internal sealed class ProcessedEvent
{
    /// <summary>Identifiant de l'événement (<c>id</c> de l'enveloppe).</summary>
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("type")]
    public string Type { get; set; } = string.Empty;

    [BsonElement("processedAt")]
    public DateTime ProcessedAt { get; set; }
}

/// <summary>
/// Mémorise les événements traités, pour ignorer un événement reçu deux fois (livraison
/// « au moins une fois » de RabbitMQ).
/// </summary>
internal sealed class ProcessedEventStore(ReportingDatabase database, TimeProvider timeProvider)
{
    public async Task<bool> ContainsAsync(string eventId, CancellationToken cancellationToken) =>
        await database.ProcessedEvents
            .Find(processed => processed.Id == eventId)
            .Limit(1)
            .AnyAsync(cancellationToken);

    public async Task MarkAsync(string eventId, string type, CancellationToken cancellationToken)
    {
        try
        {
            await database.ProcessedEvents.InsertOneAsync(
                new ProcessedEvent { Id = eventId, Type = type, ProcessedAt = timeProvider.GetUtcNow().UtcDateTime },
                cancellationToken: cancellationToken);
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // Déjà marqué (traitement concurrent du même événement) : rien à faire.
        }
    }
}
