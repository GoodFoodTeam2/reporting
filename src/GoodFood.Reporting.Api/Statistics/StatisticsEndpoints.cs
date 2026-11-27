using System.Security.Claims;
using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Security;
using Microsoft.Extensions.Options;

namespace GoodFood.Reporting.Api.Statistics;

/// <summary>Routes des statistiques d'activité (franchisés et administrateurs).</summary>
internal static class StatisticsEndpoints
{
    public static IEndpointRouteBuilder MapStatisticsEndpoints(this IEndpointRouteBuilder routes)
    {
        var statistics = routes.MapGroup("/v1/statistics")
            .RequireAuthorization(SecurityServiceCollectionExtensions.ReportingPolicy)
            .WithTags("Statistiques");

        statistics.MapGet("/activity", GetActivityAsync)
            .WithSummary("Activité par période")
            .WithDescription(
                "Commandes, paiements et livraisons du `from` au `to` inclus (AAAA-MM-JJ, 30 derniers jours par défaut, "
                + "366 jours au plus), découpés par jour, semaine ou mois (`period`). Un franchisé ne voit que son "
                + "restaurant ; un administrateur voit tous les restaurants ou celui donné par `restaurantId`.")
            .Produces<ActivityStatisticsResponse>()
            .ProducesErrors();

        statistics.MapGet("/restaurants", GetRestaurantsAsync)
            .WithSummary("Activité par restaurant")
            .WithDescription(
                "Totaux de chaque restaurant actif du `from` au `to` inclus, du plus gros chiffre d'affaires au plus "
                + "petit. Un franchisé ne reçoit que son restaurant.")
            .Produces<RestaurantStatisticsResponse>()
            .ProducesErrors();

        return routes;
    }

    /// <param name="from">Premier jour (AAAA-MM-JJ), inclus.</param>
    /// <param name="to">Dernier jour (AAAA-MM-JJ), inclus ; aujourd'hui par défaut.</param>
    /// <param name="period">Découpage : <c>day</c> (défaut), <c>week</c> ou <c>month</c>.</param>
    /// <param name="restaurantId">Restaurant (administrateur) ; pour un franchisé, son restaurant ou rien.</param>
    /// <param name="user">Utilisateur authentifié.</param>
    /// <param name="repository">Lecture des vues.</param>
    /// <param name="options">Fuseau horaire.</param>
    /// <param name="timeProvider">Horloge (date du jour).</param>
    /// <param name="cancellationToken">Annulation de la requête.</param>
    private static async Task<IResult> GetActivityAsync(
        string? from,
        string? to,
        string? period,
        string? restaurantId,
        ClaimsPrincipal user,
        StatisticsRepository repository,
        IOptions<ReportingOptions> options,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var timeZone = options.Value.TimeZoneInfo;
        var access = AccessScope.Resolve(user, restaurantId);
        if (access is AccessScope.Denied denied)
        {
            return ApiError.Result(StatusCodes.Status403Forbidden, denied.Message);
        }

        var scope = (AccessScope.Granted)access;

        var query = StatisticsQuery.Parse(from, to, period, Today(timeProvider, timeZone), out var error);
        if (query is null)
        {
            return ApiError.Result(StatusCodes.Status400BadRequest, error!);
        }

        var orders = await repository.FindActiveAsync(scope.RestaurantId, ActivityAggregator.UtcRange(query, timeZone), cancellationToken);
        return Results.Ok(ActivityAggregator.Aggregate(orders, query, timeZone, scope.RestaurantId));
    }

    /// <param name="from">Premier jour (AAAA-MM-JJ), inclus.</param>
    /// <param name="to">Dernier jour (AAAA-MM-JJ), inclus ; aujourd'hui par défaut.</param>
    /// <param name="user">Utilisateur authentifié.</param>
    /// <param name="repository">Lecture des vues.</param>
    /// <param name="options">Fuseau horaire.</param>
    /// <param name="timeProvider">Horloge (date du jour).</param>
    /// <param name="cancellationToken">Annulation de la requête.</param>
    private static async Task<IResult> GetRestaurantsAsync(
        string? from,
        string? to,
        ClaimsPrincipal user,
        StatisticsRepository repository,
        IOptions<ReportingOptions> options,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var timeZone = options.Value.TimeZoneInfo;
        var access = AccessScope.Resolve(user, requestedRestaurantId: null);
        if (access is AccessScope.Denied denied)
        {
            return ApiError.Result(StatusCodes.Status403Forbidden, denied.Message);
        }

        var scope = (AccessScope.Granted)access;

        var query = StatisticsQuery.Parse(from, to, period: null, Today(timeProvider, timeZone), out var error);
        if (query is null)
        {
            return ApiError.Result(StatusCodes.Status400BadRequest, error!);
        }

        var orders = await repository.FindActiveAsync(scope.RestaurantId, ActivityAggregator.UtcRange(query, timeZone), cancellationToken);
        return Results.Ok(ActivityAggregator.ByRestaurant(orders, query, timeZone));
    }

    private static RouteHandlerBuilder ProducesErrors(this RouteHandlerBuilder route) => route
        .Produces<ApiError>(StatusCodes.Status400BadRequest)
        .Produces<ApiError>(StatusCodes.Status401Unauthorized)
        .Produces<ApiError>(StatusCodes.Status403Forbidden);

    private static DateOnly Today(TimeProvider timeProvider, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime);
}
