namespace GoodFood.Reporting.Api.Statistics;

/// <summary>Enregistrement des statistiques dans l'injection de dépendances.</summary>
internal static class StatisticsServiceCollectionExtensions
{
    public static IServiceCollection AddStatistics(this IServiceCollection services)
    {
        services.AddOptions<ReportingOptions>()
            .BindConfiguration(ReportingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<StatisticsRepository>();
        return services;
    }
}
