using System.Diagnostics;

namespace GoodFood.Reporting.Api.Common;

/// <summary>
/// Journalise chaque requête HTTP (méthode, chemin, statut, durée) avec l'identifiant
/// <c>X-Kong-Request-Id</c> transmis par l'API Gateway, pour suivre une requête de Kong
/// jusqu'au service. La chaîne de requête et les en-têtes ne sont pas journalisés.
/// </summary>
internal sealed partial class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger)
{
    /// <summary>En-tête ajouté par Kong à chaque requête.</summary>
    public const string KongRequestIdHeader = "X-Kong-Request-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var kongRequestId = context.Request.Headers[KongRequestIdHeader].ToString();
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["kongRequestId"] = string.IsNullOrEmpty(kongRequestId) ? null : kongRequestId,
        });

        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var durationMs = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
            var path = context.Request.Path.Value ?? "/";
            LogRequest(context.Request.Method, path, context.Response.StatusCode, durationMs);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Method} {Path} {StatusCode} {DurationMs} ms")]
    private partial void LogRequest(string method, string path, int statusCode, long durationMs);
}
