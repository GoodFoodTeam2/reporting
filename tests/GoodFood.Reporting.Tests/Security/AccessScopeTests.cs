using System.Security.Claims;
using GoodFood.Reporting.Api.Security;

namespace GoodFood.Reporting.Tests.Security;

public sealed class AccessScopeTests
{
    private const string OwnRestaurant = "0193a5b0-0000-7000-8000-0000000000f1";
    private const string OtherRestaurant = "0193a5b0-0000-7000-8000-0000000000f2";

    [Fact]
    public void AdminSeesEveryRestaurantByDefault()
    {
        Assert.Equal(new AccessScope.Granted(null), AccessScope.Resolve(User("Admin"), null));
    }

    [Fact]
    public void AdminCanFilterOnAnyRestaurant()
    {
        Assert.Equal(new AccessScope.Granted(OtherRestaurant), AccessScope.Resolve(User("Admin"), $" {OtherRestaurant} "));
    }

    [Fact]
    public void FranchiseIsLimitedToItsRestaurantByDefault()
    {
        Assert.Equal(new AccessScope.Granted(OwnRestaurant), AccessScope.Resolve(User("Franchise", OwnRestaurant), null));
    }

    [Fact]
    public void FranchiseCanAskForItsOwnRestaurantWhateverTheCase()
    {
        Assert.Equal(
            new AccessScope.Granted(OwnRestaurant),
            AccessScope.Resolve(User("Franchise", OwnRestaurant), OwnRestaurant.ToUpperInvariant()));
    }

    [Fact]
    public void FranchiseCannotSeeAnotherRestaurant()
    {
        Assert.Equal(
            new AccessScope.Denied("Accès limité aux données de votre restaurant"),
            AccessScope.Resolve(User("Franchise", OwnRestaurant), OtherRestaurant));
    }

    [Fact]
    public void FranchiseWithoutRestaurantIsDenied()
    {
        Assert.Equal(
            new AccessScope.Denied("Aucun restaurant n'est associé à votre compte"),
            AccessScope.Resolve(User("Franchise"), null));
    }

    [Theory]
    [InlineData("Client")]
    [InlineData("InternalService")]
    public void OtherRolesAreDenied(string role)
    {
        Assert.Equal(
            new AccessScope.Denied("Accès réservé aux franchisés et aux administrateurs"),
            AccessScope.Resolve(User(role, OwnRestaurant), null));
    }

    private static ClaimsPrincipal User(string role, string? restaurantId = null)
    {
        var claims = new List<Claim> { new("sub", "u-1"), new("role", role) };
        if (restaurantId is not null)
        {
            claims.Add(new Claim("restaurant_id", restaurantId));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test", "sub", "role"));
    }
}
