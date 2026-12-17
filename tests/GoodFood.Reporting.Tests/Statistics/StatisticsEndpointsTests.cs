using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Statistics;
using GoodFood.Reporting.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Reporting.Tests.Statistics;

/// <summary>
/// Routes de statistiques de bout en bout : jeton, droits, lecture dans MongoDB.
/// Deux restaurants, chacun avec une commande payée et livrée le 17 novembre 2026.
/// </summary>
public sealed class StatisticsEndpointsTests : IClassFixture<StatisticsEndpointsTests.SeededApi>
{
    private const string Lyon = "0193a5b0-0000-7000-8000-0000000000f1";
    private const string Paris = "0193a5b0-0000-7000-8000-0000000000f2";
    private const string Period = "from=2026-11-16&to=2026-11-18";

    private readonly SeededApi _api;

    public StatisticsEndpointsTests(SeededApi api) => _api = api;

    [Fact]
    public async Task AnswersUnauthorizedWithoutToken()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}", token: null);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Jeton absent, invalide ou expiré");
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    public async Task AnswersUnauthorizedWithAnInvalidToken(string defect)
    {
        var token = defect switch
        {
            "signature" => TestTokens.Create("Admin", signingKey: "une-autre-clé-de-plus-de-trente-deux-caractères"),
            "issuer" => TestTokens.Create("Admin", issuer: "Autre.Emetteur"),
            "audience" => TestTokens.Create("Admin", audience: "Autre.Audience"),
            _ => TestTokens.Create("Admin", expires: DateTime.UtcNow.AddMinutes(-1)),
        };

        using var response = await GetAsync($"/v1/statistics/activity?{Period}", token);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Jeton absent, invalide ou expiré");
    }

    [Fact]
    public async Task AnswersForbiddenToAClient()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}", TestTokens.Create("Client"));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "Accès réservé aux franchisés et aux administrateurs");
    }

    [Fact]
    public async Task LimitsAFranchiseToItsRestaurant()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}", TestTokens.Franchise(Lyon));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var statistics = await response.Content.ReadFromJsonAsync<ActivityStatisticsResponse>();
        Assert.Equal(Lyon, statistics!.RestaurantId);
        Assert.Equal(1, statistics.Totals.Orders.Placed);
        Assert.Equal(2500, statistics.Totals.Payments.NetRevenueCents);
        Assert.Equal(25, statistics.Totals.Deliveries.AverageDeliveryMinutes);
        Assert.Equal(3, statistics.Periods.Count);
        Assert.Equal(1, statistics.Periods[1].Orders.Placed);
    }

    [Fact]
    public async Task ForbidsAFranchiseToReadAnotherRestaurant()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}&restaurantId={Paris}", TestTokens.Franchise(Lyon));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "Accès limité aux données de votre restaurant");
    }

    [Fact]
    public async Task ForbidsAFranchiseWithoutRestaurant()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}", TestTokens.Create("Franchise"));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "Aucun restaurant n'est associé à votre compte");
    }

    [Fact]
    public async Task ShowsEveryRestaurantToAnAdmin()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}&period=week", TestTokens.Admin());

        var statistics = await response.Content.ReadFromJsonAsync<ActivityStatisticsResponse>();
        Assert.Null(statistics!.RestaurantId);
        Assert.Equal("week", statistics.Period);
        Assert.Equal(2, statistics.Totals.Orders.Placed);
        Assert.Equal(6500, statistics.Totals.Payments.NetRevenueCents);
        Assert.Single(statistics.Periods);
    }

    [Fact]
    public async Task LetsAnAdminFilterOnARestaurant()
    {
        using var response = await GetAsync($"/v1/statistics/activity?{Period}&restaurantId={Paris}", TestTokens.Admin());

        var statistics = await response.Content.ReadFromJsonAsync<ActivityStatisticsResponse>();
        Assert.Equal(Paris, statistics!.RestaurantId);
        Assert.Equal(4000, statistics.Totals.Payments.NetRevenueCents);
    }

    [Fact]
    public async Task ReturnsNothingOutsideThePeriod()
    {
        using var response = await GetAsync("/v1/statistics/activity?from=2026-10-01&to=2026-10-31", TestTokens.Admin());

        var statistics = await response.Content.ReadFromJsonAsync<ActivityStatisticsResponse>();
        Assert.Equal(0, statistics!.Totals.Orders.Placed);
        Assert.Equal(31, statistics.Periods.Count);
    }

    [Fact]
    public async Task RejectsAnInvalidPeriod()
    {
        using var response = await GetAsync("/v1/statistics/activity?from=2026-11-30&to=2026-11-01", TestTokens.Admin());

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "La date de début (from) doit précéder la date de fin (to)");
    }

    [Fact]
    public async Task ListsEveryRestaurantForAnAdmin()
    {
        using var response = await GetAsync($"/v1/statistics/restaurants?{Period}", TestTokens.Admin());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var statistics = await response.Content.ReadFromJsonAsync<RestaurantStatisticsResponse>();
        Assert.Equal([Paris, Lyon], statistics!.Restaurants.Select(restaurant => restaurant.RestaurantId));
        Assert.Equal(["GoodFood Paris", "GoodFood Lyon"], statistics.Restaurants.Select(restaurant => restaurant.RestaurantName));
    }

    [Fact]
    public async Task ListsOnlyItsRestaurantForAFranchise()
    {
        using var response = await GetAsync($"/v1/statistics/restaurants?{Period}", TestTokens.Franchise(Paris));

        var statistics = await response.Content.ReadFromJsonAsync<RestaurantStatisticsResponse>();
        Assert.Equal([Paris], statistics!.Restaurants.Select(restaurant => restaurant.RestaurantId));
    }

    [Fact]
    public async Task DocumentsTheRoutesAndTheirSecurity()
    {
        using var client = _api.Factory.CreateClient();

        var document = await client.GetStringAsync(new Uri("/docs/v1/openapi.json", UriKind.Relative));

        Assert.Contains("/v1/statistics/activity", document, StringComparison.Ordinal);
        Assert.Contains("/v1/statistics/restaurants", document, StringComparison.Ordinal);
        Assert.Contains("\"bearer\"", document, StringComparison.Ordinal);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string? token)
    {
        using var client = _api.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string message)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(ApiError.Of((int)status, message), await response.Content.ReadFromJsonAsync<ApiError>());
    }

    /// <summary>API partagée par les tests de la classe, avec ses données de test.</summary>
    public sealed class SeededApi : IAsyncLifetime
    {
        internal ReportingApiFactory Factory { get; } = new() { ConsumerEnabled = false };

        public async Task InitializeAsync()
        {
            var repository = Factory.Services.GetRequiredService<OrderActivityRepository>();
            await SeedAsync(repository, Lyon, "GoodFood Lyon", 2500);
            await SeedAsync(repository, Paris, "GoodFood Paris", 4000);
        }

        public async Task DisposeAsync() => await Factory.DisposeAsync();

        private static async Task SeedAsync(OrderActivityRepository repository, string restaurantId, string name, long amount)
        {
            var orderId = EventSamples.NewId();
            var day = new DateTime(2026, 11, 17, 11, 0, 0, DateTimeKind.Utc);
            ActivityChange[] changes =
            [
                new OrderPlaced(orderId, "GF-1", restaurantId, name, "c-1", day, "EUR",
                    new OrderTotals(amount, 0, 0, 0, amount), [new OrderLine("p-1", "Burger", 1, amount, amount, [])]),
                new PaymentStatusChanged(orderId, Guid.CreateVersion7().ToString(), PaymentStatuses.Accepted, amount, "EUR", "stripe", day.AddMinutes(1)),
                new OrderStatusChanged(orderId, restaurantId, OrderStatuses.Paid, day.AddMinutes(1)),
                new DeliveryStatusChanged(orderId, $"d-{orderId}", restaurantId, DeliveryStatuses.InDelivery, day.AddMinutes(20)),
                new DeliveryStatusChanged(orderId, $"d-{orderId}", restaurantId, DeliveryStatuses.Delivered, day.AddMinutes(45)),
            ];
            foreach (var change in changes)
            {
                await repository.ApplyAsync(change, CancellationToken.None);
            }
        }
    }
}
