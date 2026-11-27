using System.ComponentModel.DataAnnotations;

namespace GoodFood.Reporting.Api.Events;

/// <summary>
/// Connexion à l'Event Bus RabbitMQ (variables <c>EventBus__*</c>).
/// </summary>
internal sealed class EventBusOptions
{
    public const string SectionName = "EventBus";

    /// <summary>URL AMQP du RabbitMQ (<c>amqp://utilisateur:mot-de-passe@hôte:5672/%2f</c>).</summary>
    [Required]
    [RegularExpression("^amqps?://.+", ErrorMessage = "EventBus:Url doit commencer par amqp:// ou amqps://")]
    public string Url { get; set; } = string.Empty;

    /// <summary>Exchange commun (topic) sur lequel les services publient leurs événements.</summary>
    [Required]
    public string Exchange { get; set; } = "goodfood.events";

    /// <summary>File du Reporting ; la file d'erreurs porte le même nom suivi de <c>.dead-letter</c>.</summary>
    [Required]
    public string Queue { get; set; } = "reporting.activity-events";

    /// <summary>Nombre de messages reçus d'avance, non encore acquittés.</summary>
    [Range(1, 1000)]
    public ushort Prefetch { get; set; } = 20;

    /// <summary>Lance la consommation des événements (désactivable pour certains tests).</summary>
    public bool ConsumerEnabled { get; set; } = true;
}
