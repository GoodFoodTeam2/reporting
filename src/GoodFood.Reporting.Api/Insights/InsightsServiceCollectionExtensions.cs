namespace GoodFood.Reporting.Api.Insights;

/// <summary>Enregistrement de l'aide à la décision dans l'injection de dépendances.</summary>
internal static class InsightsServiceCollectionExtensions
{
    public static IServiceCollection AddInsights(this IServiceCollection services)
    {
        services.AddSingleton<InsightsRepository>();
        return services;
    }
}
