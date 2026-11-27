using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Data;
using GoodFood.Reporting.Api.Events;
using GoodFood.Reporting.Api.Health;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

// Logs structurés en JSON, avec les scopes (identifiant de requête Kong)
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddReportingDatabase();
builder.Services.AddActivityEvents();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "GoodFood — Reporting",
        Version = "v1",
        Description = "Statistiques sur les commandes, paiements et livraisons. Exposé par Kong sous /reporting/.",
    });
    var documentation = Path.Combine(AppContext.BaseDirectory, "GoodFood.Reporting.Api.xml");
    options.IncludeXmlComments(documentation);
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

app.MapHealthEndpoints();

await app.RunAsync();

/// <summary>Point d'entrée de l'API (rendu public pour les tests d'intégration).</summary>
public partial class Program;
