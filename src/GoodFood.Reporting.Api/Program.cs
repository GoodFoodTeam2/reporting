using System.Text.Encodings.Web;
using System.Text.Json;
using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Data;
using GoodFood.Reporting.Api.Events;
using GoodFood.Reporting.Api.Health;
using GoodFood.Reporting.Api.Insights;
using GoodFood.Reporting.Api.Security;
using GoodFood.Reporting.Api.Statistics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// Logs structurés en JSON, avec les scopes (identifiant de requête Kong)
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    // Accents lisibles dans les messages (JSON valide, sans échappement \u00E9)
    options.JsonWriterOptions = new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddReportingDatabase();
builder.Services.AddActivityEvents();
builder.Services.AddReportingSecurity();
builder.Services.AddStatistics();
builder.Services.AddInsights();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "GoodFood — Reporting",
        Version = "v1",
        Description = "Statistiques sur les commandes, paiements et livraisons, et aide à la décision (ventes par produit, préférences des clients). Exposé par Kong sous /reporting/.",
    });
    var documentation = Path.Combine(AppContext.BaseDirectory, "GoodFood.Reporting.Api.xml");
    options.IncludeXmlComments(documentation);
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Jeton d'accès du service Auth (rôle Franchise ou Admin).",
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

var app = builder.Build();

// Erreurs non gérées et codes sans corps (404...) au format { statusCode, message, error }
app.UseExceptionHandler(errorApp => errorApp.Run(context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    return exception is BadHttpRequestException badRequest
        ? ApiError.WriteAsync(context, badRequest.StatusCode, "Requête invalide")
        : ApiError.WriteAsync(context, StatusCodes.Status500InternalServerError, "Erreur interne du service");
}));
app.UseStatusCodePages(context => ApiError.WriteAsync(
    context.HttpContext,
    context.HttpContext.Response.StatusCode,
    context.HttpContext.Response.StatusCode == StatusCodes.Status404NotFound ? "Route introuvable" : "Requête refusée"));

app.UseMiddleware<RequestLoggingMiddleware>();

// Documentation OpenAPI : /docs (interface) et /docs/v1/openapi.json. URL relative pour
// fonctionner aussi derrière Kong (/reporting/docs).
app.UseSwagger(options => options.RouteTemplate = "docs/{documentName}/openapi.json");
app.UseSwaggerUI(options =>
{
    options.RoutePrefix = "docs";
    options.SwaggerEndpoint("v1/openapi.json", "Reporting v1");
});

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapStatisticsEndpoints();
app.MapInsightsEndpoints();

await app.RunAsync();

/// <summary>Point d'entrée de l'API (rendu public pour les tests d'intégration).</summary>
public partial class Program;
