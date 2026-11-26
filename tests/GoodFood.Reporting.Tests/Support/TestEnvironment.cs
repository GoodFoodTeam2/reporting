namespace GoodFood.Reporting.Tests.Support;

/// <summary>
/// Dépendances des tests d'intégration : le MongoDB et le RabbitMQ du docker-compose
/// (<c>docker compose up -d mongo rabbitmq</c>), ou ceux de la CI. Ports modifiables par
/// variables d'environnement.
/// </summary>
internal static class TestEnvironment
{
    public static string MongoConnectionString { get; } =
        Environment.GetEnvironmentVariable("REPORTING_TEST_MONGO_URI") ?? "mongodb://localhost:27020";

    public static string EventBusUrl { get; } =
        Environment.GetEnvironmentVariable("REPORTING_TEST_EVENT_BUS_URL") ?? "amqp://goodfood:goodfood@localhost:5674/%2f";
}
