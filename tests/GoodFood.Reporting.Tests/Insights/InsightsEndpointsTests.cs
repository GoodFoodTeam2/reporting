using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GoodFood.Reporting.Api.Activity;
using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Insights;
using GoodFood.Reporting.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Reporting.Tests.Insights;

/// <summary>
/// Routes d'aide à la décision de bout en bout : jeton, droits, lecture dans MongoDB.
/// Lyon : 2 burgers (« À point ») vendus le 17 novembre 2026, 1 burger le 14 (période
/// précédente) ; Paris : 3 frites le 17, et une commande annulée qui ne compte pas.
/// </summary>
public sealed class InsightsEndpointsTests : IClassFixture<InsightsEndpointsTests.SeededApi>
{
    private const string Lyon = "0193a5b0-0000-7000-8000-0000000000f1";
    private const string Paris = "0193a5b0-0000-7000-8000-0000000000f2";
    private const string Period = "from=2026-11-16&to=2026-11-18";

    private readonly SeededApi _api;

    public InsightsEndpointsTests(SeededApi api) => _api = api;

    [Theory]
    [InlineData("/v1/insights/products")]
    [InlineData("/v1/insights/preferences")]
    public async Task AnswersUnauthorizedWithoutToken(string path)
    {
        using var response = await GetAsync($"{path}?{Period}", token: null);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "Jeton absent, invalide ou expiré");
    }

    [Theory]
    [InlineData("/v1/insights/products")]
    [InlineData("/v1/insights/preferences")]
    public async Task AnswersForbiddenToAClient(string path)
    {
        using var response = await GetAsync($"{path}?{Period}", TestTokens.Create("Client"));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "Accès réservé aux franchisés et aux administrateurs");
    }

    [Theory]
    [InlineData("/v1/insights/products")]
    [InlineData("/v1/insights/preferences")]
    public async Task ForbidsAFranchiseToReadAnotherRestaurant(string path)
    {
        using var response = await GetAsync($"{path}?{Period}&restaurantId={Paris}", TestTokens.Franchise(Lyon));

        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "Accès limité aux données de votre restaurant");
    }

    [Fact]
    public async Task ShowsAFranchiseItsBestSellersAndTheirTrend()
    {
        using var response = await GetAsync($"/v1/insights/products?{Period}", TestTokens.Franchise(Lyon));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var insights = await response.Content.ReadFromJsonAsync<ProductInsightsResponse>();
        Assert.Equal(Lyon, insights!.RestaurantId);
        Assert.Equal((new DateOnly(2026, 11, 13), new DateOnly(2026, 11, 15)), (insights.PreviousFrom, insights.PreviousTo));
        Assert.Equal(1, insights.Orders);
        var burger = Assert.Single(insights.Products);
        Assert.Equal(
            new ProductInsight("p-burger", "Burger", 2, 2000, 1, 1, 0, 1, 100, "up"),
            burger);
    }

    [Fact]
    public async Task ShowsEveryRestaurantToAnAdmin()
    {
        using var response = await GetAsync($"/v1/insights/products?{Period}", TestTokens.Admin());

        var insights = await response.Content.ReadFromJsonAsync<ProductInsightsResponse>();
        Assert.Null(insights!.RestaurantId);
        Assert.Equal(2, insights.Orders);
        Assert.Equal(["p-fries", "p-burger"], insights.Products.Select(product => product.ProductId));
    }

    [Fact]
    public async Task LetsAnAdminFilterOnARestaurantAndLimitTheList()
    {
        using var response = await GetAsync($"/v1/insights/products?{Period}&restaurantId={Paris}&limit=1", TestTokens.Admin());

        var insights = await response.Content.ReadFromJsonAsync<ProductInsightsResponse>();
        Assert.Equal(Paris, insights!.RestaurantId);
        Assert.Equal(["p-fries"], insights.Products.Select(product => product.ProductId));
    }

    [Fact]
    public async Task RejectsAnInvalidLimit()
    {
        using var response = await GetAsync($"/v1/insights/products?{Period}&limit=500", TestTokens.Admin());

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "La limite (limit) doit être un entier entre 1 et 100");
    }

    [Fact]
    public async Task ShowsCustomerPreferences()
    {
        using var response = await GetAsync($"/v1/insights/preferences?{Period}", TestTokens.Franchise(Lyon));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preferences = await response.Content.ReadFromJsonAsync<PreferenceInsightsResponse>();
        Assert.Equal(Lyon, preferences!.RestaurantId);
        Assert.Equal(new CustomerLoyalty(1, 0, 0, 1), preferences.Customers);
        var cooking = Assert.Single(preferences.Options);
        Assert.Equal(("Cuisson", 2), (cooking.Option, cooking.Quantity));
        Assert.Equal([new ChoicePreference("À point", 2, 100)], cooking.Choices);
        // Mardi 17 novembre, 12:00 à Paris
        Assert.Equal(new WeekdayPreference("tuesday", 1, 100), preferences.Weekdays[1]);
        Assert.Equal(new HourPreference(12, 1, 100), preferences.Hours[12]);
    }

    [Fact]
    public async Task RejectsAnInvalidPeriodForPreferences()
    {
        using var response = await GetAsync("/v1/insights/preferences?from=2026-11-30&to=2026-11-01", TestTokens.Admin());

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "La date de début (from) doit précéder la date de fin (to)");
    }

    [Fact]
    public async Task DocumentsTheRoutes()
    {
        using var client = _api.Factory.CreateClient();

        var document = await client.GetStringAsync(new Uri("/docs/v1/openapi.json", UriKind.Relative));

        Assert.Contains("/v1/insights/products", document, StringComparison.Ordinal);
        Assert.Contains("/v1/insights/preferences", document, StringComparison.Ordinal);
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
            var cooked = new OrderLineChoice("Cuisson", "À point");
            // 11:00 UTC = 12:00 à Paris
            await SeedAsync(repository, Lyon, "c-lyon", Day(17), new OrderLine("p-burger", "Burger", 2, 1000, 2000, [cooked]));
            await SeedAsync(repository, Lyon, "c-lyon", Day(14), new OrderLine("p-burger", "Burger", 1, 1000, 1000, [cooked]));
            await SeedAsync(repository, Paris, "c-paris", Day(17), new OrderLine("p-fries", "Frites", 3, 400, 1200, []));
            await SeedAsync(repository, Paris, "c-paris", Day(17), new OrderLine("p-salad", "Salade", 5, 800, 4000, []), cancelled: true);
        }

        public async Task DisposeAsync() => await Factory.DisposeAsync();

        private static DateTime Day(int day) => new(2026, 11, day, 11, 0, 0, DateTimeKind.Utc);

        private static async Task SeedAsync(
            OrderActivityRepository repository, string restaurantId, string customerId, DateTime at, OrderLine line, bool cancelled = false)
        {
            var orderId = EventSamples.NewId();
            List<ActivityChange> changes =
            [
                new OrderPlaced(orderId, "GF-1", restaurantId, null, customerId, at, "EUR",
                    new OrderTotals(line.LineTotalCents, 0, 0, 0, line.LineTotalCents), [line]),
                new OrderStatusChanged(orderId, restaurantId, OrderStatuses.Paid, at.AddMinutes(1)),
            ];
            if (cancelled)
            {
                changes.Add(new OrderStatusChanged(orderId, restaurantId, OrderStatuses.Cancelled, at.AddMinutes(10)));
            }

            foreach (var change in changes)
            {
                await repository.ApplyAsync(change, CancellationToken.None);
            }
        }
    }
}
