using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EmployeeManagement.Api.Health;

/// <summary>
/// Writes a small JSON health report. Only check names and statuses are exposed; exception messages and
/// connection details stay in the logs, so the anonymous endpoint leaks nothing sensitive.
/// </summary>
public static class HealthResponseWriter
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";

        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = (long)report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString()
            })
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
