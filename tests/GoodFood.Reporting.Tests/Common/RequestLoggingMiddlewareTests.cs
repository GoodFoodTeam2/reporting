using GoodFood.Reporting.Api.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GoodFood.Reporting.Tests.Common;

public sealed class RequestLoggingMiddlewareTests
{
    [Fact]
    public async Task WritesTheKongRequestIdInAReadableScope()
    {
        var logger = new ScopeRecordingLogger();
        var middleware = new RequestLoggingMiddleware(_ => Task.CompletedTask, logger);
        var context = new DefaultHttpContext();
        context.Request.Headers[RequestLoggingMiddleware.KongRequestIdHeader] = "da1bfe0c8f43cc74";

        await middleware.InvokeAsync(context);

        var scope = Assert.Single(logger.Scopes);
        Assert.Equal("KongRequestId:da1bfe0c8f43cc74", scope.ToString());
        var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(scope);
        Assert.Contains(fields, field => field.Key == "kongRequestId" && Equals(field.Value, "da1bfe0c8f43cc74"));
    }

    [Fact]
    public async Task WritesANullKongRequestIdWithoutTheHeader()
    {
        var logger = new ScopeRecordingLogger();
        var middleware = new RequestLoggingMiddleware(_ => Task.CompletedTask, logger);

        await middleware.InvokeAsync(new DefaultHttpContext());

        var fields = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(Assert.Single(logger.Scopes));
        Assert.Contains(fields, field => field.Key == "kongRequestId" && field.Value is null);
    }

    private sealed class ScopeRecordingLogger : ILogger<RequestLoggingMiddleware>
    {
        public List<object> Scopes { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            Scopes.Add(state);
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }
    }
}
