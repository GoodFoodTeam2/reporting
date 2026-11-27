using Microsoft.AspNetCore.WebUtilities;

namespace GoodFood.Reporting.Api.Common;

/// <summary>
/// Corps des réponses d'erreur, au format des services NestJS de GoodFood.
/// </summary>
/// <param name="StatusCode">Code HTTP de la réponse.</param>
/// <param name="Message">Explication lisible de l'erreur, en français.</param>
/// <param name="Error">Libellé standard du code HTTP (<c>Bad Request</c>, <c>Forbidden</c>...).</param>
public sealed record ApiError(int StatusCode, string Message, string Error)
{
    /// <summary>Construit l'erreur d'un code HTTP, avec son libellé standard.</summary>
    public static ApiError Of(int statusCode, string message) =>
        new(statusCode, message, ReasonPhrases.GetReasonPhrase(statusCode));

    /// <summary>Résultat de route portant cette erreur.</summary>
    public static IResult Result(int statusCode, string message) =>
        Results.Json(Of(statusCode, message), statusCode: statusCode);

    /// <summary>Écrit l'erreur directement dans la réponse (middlewares, authentification).</summary>
    public static Task WriteAsync(HttpContext context, int statusCode, string message)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(Of(statusCode, message));
    }
}
