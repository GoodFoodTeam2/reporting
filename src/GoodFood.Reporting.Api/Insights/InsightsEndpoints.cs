using System.Security.Claims;
using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Security;
using GoodFood.Reporting.Api.Statistics;
using Microsoft.Extensions.Options;

namespace GoodFood.Reporting.Api.Insights;

/// <summary>Routes d'aide à la décision : ventes par produit et préférences des clients.</summary>
internal static class InsightsEndpoints
{
    public static IEndpointRouteBuilder MapInsightsEndpoints(this IEndpointRouteBuilder routes)
    {
        var insights = routes.MapGroup("/v1/insights")
            .RequireAuthorization(SecurityServiceCollectionExtensions.ReportingPolicy)
            .WithTags("Aide à la décision");

        insights.MapGet("/products", GetProductsAsync)
            .WithSummary("Produits les plus vendus et tendances")
            .WithDescription(
                "Quantités, chiffre d'affaires et clients de chaque produit vendu du `from` au `to` inclus (AAAA-MM-JJ, "
                + "30 derniers jours par défaut, 366 jours au plus), comparés à la période précédente de même durée. "
                + "Du plus vendu au moins vendu, `limit` produits (20 par défaut, 100 au plus). Un franchisé ne voit "
                + "que son restaurant ; un administrateur voit tous les restaurants ou celui donné par `restaurantId`.")
            .Produces<ProductInsightsResponse>()
            .ProducesErrors();

        insights.MapGet("/preferences", GetPreferencesAsync)
            .WithSummary("Préférences des clients")
            .WithDescription(
                "Fidélité des clients, choix les plus demandés pour chaque option des produits (cuisson, taille...) "
                + "et répartition des commandes par jour de la semaine et par heure, du `from` au `to` inclus. "
                + "Mêmes droits que `/v1/insights/products`.")
            .Produces<PreferenceInsightsResponse>()
            .ProducesErrors();

        return routes;
    }

    /// <param name="from">Premier jour (AAAA-MM-JJ), inclus.</param>
    /// <param name="to">Dernier jour (AAAA-MM-JJ), inclus ; aujourd'hui par défaut.</param>
    /// <param name="limit">Nombre de produits renvoyés (20 par défaut, 100 au plus).</param>
    /// <param name="restaurantId">Restaurant (administrateur) ; pour un franchisé, son restaurant ou rien.</param>
    /// <param name="user">Utilisateur authentifié.</param>
    /// <param name="repository">Lecture des vues.</param>
    /// <param name="options">Fuseau horaire.</param>
    /// <param name="timeProvider">Horloge (date du jour).</param>
    /// <param name="cancellationToken">Annulation de la requête.</param>
    private static async Task<IResult> GetProductsAsync(
        string? from,
        string? to,
        string? limit,
        string? restaurantId,
        ClaimsPrincipal user,
        InsightsRepository repository,
        IOptions<ReportingOptions> options,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var timeZone = options.Value.TimeZoneInfo;
        if (!TryResolve(user, restaurantId, from, to, limit, timeProvider, timeZone, out var scope, out var query, out var error))
        {
            return error;
        }

        // Période précédente et période analysée, en une seule lecture
        var range = new UtcRange(
            ActivityAggregator.UtcRange(query.Previous, timeZone).Start,
            ActivityAggregator.UtcRange(query.Current, timeZone).End);
        var orders = await repository.FindPaidAsync(scope, range, cancellationToken);
        return Results.Ok(InsightsAggregator.Products(orders, query, timeZone, scope));
    }

    /// <param name="from">Premier jour (AAAA-MM-JJ), inclus.</param>
    /// <param name="to">Dernier jour (AAAA-MM-JJ), inclus ; aujourd'hui par défaut.</param>
    /// <param name="restaurantId">Restaurant (administrateur) ; pour un franchisé, son restaurant ou rien.</param>
    /// <param name="user">Utilisateur authentifié.</param>
    /// <param name="repository">Lecture des vues.</param>
    /// <param name="options">Fuseau horaire.</param>
    /// <param name="timeProvider">Horloge (date du jour).</param>
    /// <param name="cancellationToken">Annulation de la requête.</param>
    private static async Task<IResult> GetPreferencesAsync(
        string? from,
        string? to,
        string? restaurantId,
        ClaimsPrincipal user,
        InsightsRepository repository,
        IOptions<ReportingOptions> options,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var timeZone = options.Value.TimeZoneInfo;
        if (!TryResolve(user, restaurantId, from, to, limit: null, timeProvider, timeZone, out var scope, out var query, out var error))
        {
            return error;
        }

        var orders = await repository.FindPaidAsync(scope, ActivityAggregator.UtcRange(query.Current, timeZone), cancellationToken);
        return Results.Ok(InsightsAggregator.Preferences(orders, query, timeZone, scope));
    }

    /// <summary>Droits (403) puis paramètres (400), dans le même ordre que les statistiques.</summary>
    private static bool TryResolve(
        ClaimsPrincipal user,
        string? restaurantId,
        string? from,
        string? to,
        string? limit,
        TimeProvider timeProvider,
        TimeZoneInfo timeZone,
        out string? scope,
        out InsightsQuery query,
        out IResult error)
    {
        scope = null;
        query = null!;
        error = Results.Empty;

        var access = AccessScope.Resolve(user, restaurantId);
        if (access is AccessScope.Denied denied)
        {
            error = ApiError.Result(StatusCodes.Status403Forbidden, denied.Message);
            return false;
        }

        scope = ((AccessScope.Granted)access).RestaurantId;

        var parsed = InsightsQuery.Parse(from, to, limit, StatisticsQuery.Today(timeProvider, timeZone), out var message);
        if (parsed is null)
        {
            error = ApiError.Result(StatusCodes.Status400BadRequest, message!);
            return false;
        }

        query = parsed;
        return true;
    }
}
