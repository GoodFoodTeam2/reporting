using System.Security.Claims;

namespace GoodFood.Reporting.Api.Security;

/// <summary>Rôles et claims du service Auth, à l'identique.</summary>
internal static class AuthClaims
{
    public const string Role = "role";
    public const string RestaurantId = "restaurant_id";
    public const string Subject = "sub";

    public const string Franchise = "Franchise";
    public const string Admin = "Admin";
}

/// <summary>Données qu'un utilisateur peut consulter.</summary>
internal abstract record AccessScope
{
    /// <summary>
    /// Restaurant à appliquer en filtre, selon l'utilisateur et le restaurant demandé :
    /// <list type="bullet">
    /// <item>administrateur : le restaurant demandé, ou tous si aucun ;</item>
    /// <item>franchisé : son restaurant (claim <c>restaurant_id</c>) uniquement ; demander un
    /// autre restaurant est refusé ;</item>
    /// <item>autre rôle : refusé.</item>
    /// </list>
    /// </summary>
    public static AccessScope Resolve(ClaimsPrincipal user, string? requestedRestaurantId)
    {
        var requested = string.IsNullOrWhiteSpace(requestedRestaurantId) ? null : requestedRestaurantId.Trim();

        if (user.IsInRole(AuthClaims.Admin))
        {
            return new Granted(requested);
        }

        if (!user.IsInRole(AuthClaims.Franchise))
        {
            return new Denied("Accès réservé aux franchisés et aux administrateurs");
        }

        var ownRestaurant = user.FindFirstValue(AuthClaims.RestaurantId);
        if (string.IsNullOrWhiteSpace(ownRestaurant))
        {
            return new Denied("Aucun restaurant n'est associé à votre compte");
        }

        return requested is null || SameId(requested, ownRestaurant)
            ? new Granted(ownRestaurant)
            : new Denied("Accès limité aux données de votre restaurant");
    }

    private static bool SameId(string left, string right) =>
        Guid.TryParse(left, out var leftGuid) && Guid.TryParse(right, out var rightGuid)
            ? leftGuid == rightGuid
            : string.Equals(left, right, StringComparison.Ordinal);

    /// <summary>Accès accordé ; <see cref="RestaurantId"/> nul : tous les restaurants.</summary>
    public sealed record Granted(string? RestaurantId) : AccessScope;

    /// <summary>Accès refusé (403), avec la raison affichée.</summary>
    public sealed record Denied(string Message) : AccessScope;
}
