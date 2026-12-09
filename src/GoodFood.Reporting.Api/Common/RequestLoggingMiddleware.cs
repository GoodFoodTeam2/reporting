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
        using var scope = logger.BeginScope(
            new KongRequestScope(string.IsNullOrEmpty(kongRequestId) ? null : kongRequestId));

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

    /// <summary>
    /// Portée des journaux d'une requête : le champ <c>kongRequestId</c>, et un
    /// <c>Message</c> lisible (« KongRequestId:… ») dans la console JSON, au lieu du nom du type
    /// qu'y écrirait un <see cref="Dictionary{TKey, TValue}"/>.
    /// </summary>
    internal sealed class KongRequestScope(string? kongRequestId) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        private readonly KeyValuePair<string, object?> field = new("kongRequestId", kongRequestId);

        public int Count => 1;

        public KeyValuePair<string, object?> this[int index] =>
            index == 0 ? field : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return field;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString() => $"KongRequestId:{field.Value ?? "(aucun)"}";
    }
}
