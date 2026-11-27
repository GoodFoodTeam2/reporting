using System.Text;
using GoodFood.Reporting.Api.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GoodFood.Reporting.Api.Security;

/// <summary>Authentification par jeton de l'Auth et règles d'accès du Reporting.</summary>
internal static class SecurityServiceCollectionExtensions
{
    /// <summary>Politique des routes de statistiques : franchisés et administrateurs.</summary>
    public const string ReportingPolicy = "Reporting";

    public static IServiceCollection AddReportingSecurity(this IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configuration lue à la résolution (et non au démarrage du Program) : validée par
        // les options typées, et remplaçable dans les tests.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = AuthClaims.Subject,
                    RoleClaimType = AuthClaims.Role,
                };
                bearer.Events = new JwtBearerEvents
                {
                    OnChallenge = context =>
                    {
                        context.HandleResponse();
                        return ApiError.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "Jeton absent, invalide ou expiré");
                    },
                    OnForbidden = context => ApiError.WriteAsync(
                        context.HttpContext, StatusCodes.Status403Forbidden, "Accès réservé aux franchisés et aux administrateurs"),
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(ReportingPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(AuthClaims.Franchise, AuthClaims.Admin));
        return services;
    }
}
