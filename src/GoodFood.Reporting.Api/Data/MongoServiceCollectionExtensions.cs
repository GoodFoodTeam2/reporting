using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace GoodFood.Reporting.Api.Data;

/// <summary>Enregistrement de MongoDB dans l'injection de dépendances.</summary>
internal static class MongoServiceCollectionExtensions
{
    /// <summary>Délai pour trouver un serveur MongoDB avant de considérer la base indisponible.</summary>
    private static readonly TimeSpan ServerSelectionTimeout = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddReportingDatabase(this IServiceCollection services)
    {
        services.AddOptions<MongoOptions>()
            .BindConfiguration(MongoOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IMongoClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<MongoOptions>>().Value;
            var settings = MongoClientSettings.FromConnectionString(options.ConnectionString);
            settings.ServerSelectionTimeout = ServerSelectionTimeout;
            settings.ApplicationName = "reporting-service";
            return new MongoClient(settings);
        });
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<MongoOptions>>().Value;
            return new ReportingDatabase(provider.GetRequiredService<IMongoClient>().GetDatabase(options.Database));
        });
        services.AddHostedService<DatabaseInitializer>();
        return services;
    }
}
