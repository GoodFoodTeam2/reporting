using GoodFood.Reporting.Api.Common;
using GoodFood.Reporting.Api.Data;

namespace GoodFood.Reporting.Api.Health;

/// <summary>Réponse de la route de santé.</summary>
/// <param name="Status">Toujours <c>ok</c> quand le service et sa base répondent.</param>
public sealed record HealthResponse(string Status);

/// <summary>Route de santé, utilisée par Kong et l'orchestrateur.</summary>
internal static class HealthEndpoints
{
    // Sous les 2 s que Kong accorde à sa vérification de santé (SCRUM-126) : un 503 à temps
    // plutôt qu'un délai dépassé côté Kong.
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(2);

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/v1/health", CheckAsync)
            .AllowAnonymous()
            .WithTags("Santé")
            .WithSummary("État du service")
            .WithDescription("Sans authentification. 200 si le service et sa base MongoDB répondent, 503 sinon.")
            .Produces<HealthResponse>(StatusCodes.Status200OK)
            .Produces<ApiError>(StatusCodes.Status503ServiceUnavailable);
        return routes;
    }

    private static async Task<IResult> CheckAsync(ReportingDatabase database, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PingTimeout);
        try
        {
            await database.PingAsync(timeout.Token);
            return Results.Ok(new HealthResponse("ok"));
        }
        catch (Exception exception) when (MongoErrors.IsTransient(exception) || exception is OperationCanceledException)
        {
            return ApiError.Result(StatusCodes.Status503ServiceUnavailable, "Base de données indisponible");
        }
    }
}
