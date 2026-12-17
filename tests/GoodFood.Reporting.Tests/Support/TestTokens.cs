using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GoodFood.Reporting.Tests.Support;

/// <summary>Jetons au format du service Auth (HS256, <c>sub</c>, <c>role</c>, <c>restaurant_id</c>).</summary>
internal static class TestTokens
{
    public const string SigningKey = "clé-de-test-du-reporting-au-moins-32-caractères";
    public const string Issuer = "GoodFood.Auth";
    public const string Audience = "GoodFood.Services";

    public static string Admin() => Create("Admin");

    public static string Franchise(string restaurantId) => Create("Franchise", restaurantId);

    public static string Create(
        string role,
        string? restaurantId = null,
        string signingKey = SigningKey,
        string issuer = Issuer,
        string audience = Audience,
        DateTime? expires = null)
    {
        var claims = new List<Claim>
        {
            new("sub", Guid.CreateVersion7().ToString()),
            new("role", role),
        };
        if (restaurantId is not null)
        {
            claims.Add(new Claim("restaurant_id", restaurantId));
        }

        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(15);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = issuer,
            Audience = audience,
            NotBefore = expiresAt.AddMinutes(-30),
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
        });
    }
}
