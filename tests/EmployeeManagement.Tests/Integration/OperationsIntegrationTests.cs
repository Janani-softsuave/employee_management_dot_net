using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EmployeeManagement.Tests.Integration;

/// <summary>Health checks, correlation ids, security headers and the Dapper-backed summary endpoint.</summary>
public class OperationsIntegrationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public OperationsIntegrationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    // Protects: liveness works anonymously (load balancers cannot send tokens).
    [Fact]
    public async Task HealthLive_Anonymous_Returns200()
    {
        var response = await _factory.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", (await response.ReadJsonAsync()).GetProperty("status").GetString());
    }

    // Protects: readiness really exercises the database check and reports it by name only (no secrets).
    [Fact]
    public async Task HealthReady_DatabaseUp_ReturnsHealthyWithDatabaseCheck()
    {
        var response = await _factory.CreateClient().GetAsync("/health/ready");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("database", body.GetProperty("checks")[0].GetProperty("name").GetString());
        Assert.Equal("Healthy", body.GetProperty("checks")[0].GetProperty("status").GetString());
    }

    // Protects: an unhealthy dependency turns readiness into 503 so orchestrators stop routing traffic.
    // The failing dependency is substituted with a stub health check.
    [Fact]
    public async Task HealthReady_DependencyFails_Returns503()
    {
        using var failing = new ApiFactory(services =>
            services.Configure<HealthCheckServiceOptions>(options =>
                options.Registrations.Add(new HealthCheckRegistration(
                    "payment-gateway",
                    _ => new AlwaysUnhealthyCheck(),
                    failureStatus: null,
                    tags: ["ready"]))));

        var response = await failing.CreateClient().GetAsync("/health/ready");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", body.GetProperty("status").GetString());
        Assert.DoesNotContain("secret", body.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    // Protects: a safe caller-supplied correlation id is reused; an unsafe one (log forging) is replaced.
    [Fact]
    public async Task CorrelationId_SafeIsEchoed_UnsafeIsReplaced()
    {
        var client = _factory.CreateClient();

        var safe = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        safe.Headers.Add("X-Correlation-ID", "demo-123");
        var unsafeRequest = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        unsafeRequest.Headers.TryAddWithoutValidation("X-Correlation-ID", "bad value with spaces!");

        var safeResponse = await client.SendAsync(safe);
        var unsafeResponse = await client.SendAsync(unsafeRequest);

        Assert.Equal("demo-123", safeResponse.Headers.GetValues("X-Correlation-ID").Single());
        Assert.NotEqual("bad value with spaces!", unsafeResponse.Headers.GetValues("X-Correlation-ID").Single());
    }

    // Protects: API hardening headers are present on every response.
    [Fact]
    public async Task Responses_IncludeSecurityHeaders()
    {
        var response = await _factory.CreateClient().GetAsync("/health/live");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    // Protects: the Dapper SQL (join, group by, parameter) returns correct aggregates over the seeded data.
    // Seed: Engineering has 2 active employees (85000, 72000), HR has 1 (64000), Finance has only an inactive one.
    [Fact]
    public async Task DepartmentSummary_Dapper_AggregatesActiveEmployeesInSql()
    {
        var client = await _factory.AsUserAsync();

        var response = await client.GetAsync("/api/departments/summary");
        var rows = (await response.ReadJsonAsync()).EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var engineering = rows.Single(r => r.GetProperty("departmentName").GetString() == "Engineering");
        Assert.Equal(2, engineering.GetProperty("employeeCount").GetInt32());
        Assert.Equal(78500m, engineering.GetProperty("averageSalary").GetDecimal());
        Assert.DoesNotContain(rows, r => r.GetProperty("departmentName").GetString() == "Finance");
    }

    // Protects: the SQL parameter is applied (minSalary filters rows) and is bound, not concatenated.
    [Fact]
    public async Task DepartmentSummary_MinSalaryParameter_FiltersRows()
    {
        var client = await _factory.AsUserAsync();

        var response = await client.GetAsync("/api/departments/summary?minSalary=80000");
        var rows = (await response.ReadJsonAsync()).EnumerateArray().ToList();

        var only = Assert.Single(rows);
        Assert.Equal("Engineering", only.GetProperty("departmentName").GetString());
        Assert.Equal(1, only.GetProperty("employeeCount").GetInt32());
        Assert.Equal(85000m, only.GetProperty("averageSalary").GetDecimal());
    }

    // Protects: hostile input is only ever data. A value that would break out of string-built SQL is rejected
    // by model binding (400) and cannot alter the query.
    [Fact]
    public async Task DepartmentSummary_SqlInjectionAttempt_Returns400AndTablesSurvive()
    {
        var client = await _factory.AsUserAsync();

        var attack = await client.GetAsync("/api/departments/summary?minSalary=0;DROP%20TABLE%20Employees;--");
        var still = await client.GetAsync("/api/departments/summary");

        Assert.Equal(HttpStatusCode.BadRequest, attack.StatusCode);
        Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        Assert.NotEmpty((await still.ReadJsonAsync()).EnumerateArray());
    }

    [Fact]
    public async Task DepartmentSummary_NegativeMinSalary_Returns400()
    {
        var client = await _factory.AsUserAsync();

        var response = await client.GetAsync("/api/departments/summary?minSalary=-5");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed class AlwaysUnhealthyCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(HealthCheckResult.Unhealthy("connection string: secret-value"));
    }
}
