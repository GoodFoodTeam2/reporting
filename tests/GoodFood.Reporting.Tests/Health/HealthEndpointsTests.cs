using System.Net;
using System.Net.Http.Json;
using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Health;
using GoodFood.Reporting.Tests.Support;

namespace GoodFood.Reporting.Tests.Health;

public sealed class HealthEndpointsTests
{
    [Fact]
    public async Task Answers200WhenTheDatabaseResponds()
    {
        await using var factory = new ReportingApiFactory { ConsumerEnabled = false };
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/v1/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new HealthResponse("ok"), await response.Content.ReadFromJsonAsync<HealthResponse>());
    }

    [Fact]
    public async Task Answers503WhenTheDatabaseIsUnreachable()
    {
        await using var factory = new ReportingApiFactory
        {
            ConsumerEnabled = false,
            MongoConnectionString = "mongodb://localhost:1",
        };
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/v1/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(
            new ApiError(503, "Base de données indisponible", "Service Unavailable"),
            await response.Content.ReadFromJsonAsync<ApiError>());
    }

    [Fact]
    public async Task AnswersUnknownRoutesInTheCommonErrorFormat()
    {
        await using var factory = new ReportingApiFactory { ConsumerEnabled = false };
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/v1/unknown", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(new ApiError(404, "Route introuvable", "Not Found"), await response.Content.ReadFromJsonAsync<ApiError>());
    }

    [Fact]
    public async Task PublishesTheOpenapiDocumentUnderDocs()
    {
        await using var factory = new ReportingApiFactory { ConsumerEnabled = false };
        using var client = factory.CreateClient();

        var document = await client.GetStringAsync(new Uri("/docs/v1/openapi.json", UriKind.Relative));

        Assert.Contains("/v1/health", document, StringComparison.Ordinal);
    }
}
