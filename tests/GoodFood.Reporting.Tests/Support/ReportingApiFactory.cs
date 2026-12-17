using GoodFood.Reporting.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using RabbitMQ.Client;

namespace GoodFood.Reporting.Tests.Support;

/// <summary>
/// API lancée en mémoire, branchée sur le MongoDB et le RabbitMQ de test. Chaque instance a
/// sa propre base, son propre exchange et sa propre file : les tests restent indépendants.
/// </summary>
internal sealed class ReportingApiFactory : WebApplicationFactory<Program>
{
    private readonly string _suffix = Guid.NewGuid().ToString("N");

    public bool ConsumerEnabled { get; init; } = true;

    public string MongoConnectionString { get; init; } = TestEnvironment.MongoConnectionString;

    public string DatabaseName => $"reporting_test_{_suffix}";

    public string Exchange => $"test.goodfood.events.{_suffix}";

    public string Queue => $"test.reporting.activity-events.{_suffix}";

    public string DeadLetterQueue => $"{Queue}.dead-letter";

    public ReportingDatabase Database => Services.GetRequiredService<ReportingDatabase>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Mongo:ConnectionString", MongoConnectionString);
        builder.UseSetting("Mongo:Database", DatabaseName);
        builder.UseSetting("EventBus:Url", TestEnvironment.EventBusUrl);
        builder.UseSetting("EventBus:Exchange", Exchange);
        builder.UseSetting("EventBus:Queue", Queue);
        builder.UseSetting("EventBus:ConsumerEnabled", ConsumerEnabled ? "true" : "false");
        builder.UseSetting("Jwt:SigningKey", TestTokens.SigningKey);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (MongoConnectionString == TestEnvironment.MongoConnectionString)
        {
            await new MongoClient(MongoConnectionString).DropDatabaseAsync(DatabaseName);
        }

        if (ConsumerEnabled)
        {
            var factory = new ConnectionFactory { Uri = new Uri(TestEnvironment.EventBusUrl) };
            await using var connection = await factory.CreateConnectionAsync();
            await using var channel = await connection.CreateChannelAsync();
            await channel.QueueDeleteAsync(Queue);
            await channel.QueueDeleteAsync(DeadLetterQueue);
            await channel.ExchangeDeleteAsync(DeadLetterQueue);
            await channel.ExchangeDeleteAsync(Exchange);
        }
    }
}
