using GoodFood.Reporting.Api.Activity;

namespace GoodFood.Reporting.Api.Events;

/// <summary>Enregistrement de la consommation des événements dans l'injection de dépendances.</summary>
internal static class EventsServiceCollectionExtensions
{
    public static IServiceCollection AddActivityEvents(this IServiceCollection services)
    {
        services.AddOptions<EventBusOptions>()
            .BindConfiguration(EventBusOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<OrderActivityRepository>();
        services.AddSingleton<ProcessedEventStore>();
        services.AddSingleton<ActivityEventHandler>();
        services.AddHostedService<ActivityEventsConsumer>();
        return services;
    }
}
