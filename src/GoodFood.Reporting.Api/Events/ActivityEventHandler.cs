using GoodFood.Reporting.Api.Activity;

namespace GoodFood.Reporting.Api.Events;

/// <summary>Décision prise pour un message.</summary>
internal enum EventOutcome
{
    /// <summary>Traité : le message est acquitté.</summary>
    Processed,

    /// <summary>Déjà traité (message rejoué) : acquitté sans rien refaire.</summary>
    Duplicate,

    /// <summary>Invalide : envoyé dans la file d'erreurs.</summary>
    Rejected,
}

/// <summary>Résultat du traitement d'un message.</summary>
internal sealed record EventHandlingResult(EventOutcome Outcome, string? EventId, string? Type, string? Reason = null);

/// <summary>
/// Traite un message de l'Event Bus : lecture, dédoublonnage par <c>id</c>, mise à jour de la
/// vue de la commande. Une erreur de la base remonte à l'appelant, qui réessaie.
/// </summary>
internal sealed class ActivityEventHandler(OrderActivityRepository activity, ProcessedEventStore processedEvents)
{
    public async Task<EventHandlingResult> HandleAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        var result = ActivityEventParser.Parse(body.Span);
        if (result is not ParsedEvent parsed)
        {
            var invalid = (InvalidEvent)result;
            return new EventHandlingResult(EventOutcome.Rejected, invalid.Id, invalid.Type, invalid.Reason);
        }

        if (await processedEvents.ContainsAsync(parsed.Id, cancellationToken))
        {
            return new EventHandlingResult(EventOutcome.Duplicate, parsed.Id, parsed.Type);
        }

        // La mise à jour est idempotente : si le service s'arrête entre ces deux écritures,
        // le message relivré rejoue la mise à jour sans changer le résultat.
        await activity.ApplyAsync(parsed.Change, cancellationToken);
        await processedEvents.MarkAsync(parsed.Id, parsed.Type, cancellationToken);
        return new EventHandlingResult(EventOutcome.Processed, parsed.Id, parsed.Type);
    }
}
