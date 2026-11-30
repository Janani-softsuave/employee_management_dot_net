using System.Text.RegularExpressions;

namespace EmployeeManagement.Api.Middleware;

/// <summary>
/// Gives every request a correlation id so all log lines (and the error response) of one request can be tied
/// together. A caller-supplied <c>X-Correlation-ID</c> is reused when it is safe; otherwise a new one is made.
/// </summary>
public partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context.Request.Headers[HeaderName].ToString());

        context.Items[ItemKey] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Every log written inside this scope carries CorrelationId as a structured property.
        using (_logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            await _next(context);
        }
    }

    /// <summary>
    /// Accepts only short, plain ids. Anything else (empty, too long, control characters, newlines) is replaced,
    /// which prevents log forging through a crafted header.
    /// </summary>
    public static string ResolveCorrelationId(string? incoming) =>
        !string.IsNullOrWhiteSpace(incoming) && SafeId().IsMatch(incoming)
            ? incoming
            : Guid.NewGuid().ToString("N");

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex SafeId();
}
