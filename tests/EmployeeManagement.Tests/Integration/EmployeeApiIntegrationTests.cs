using System.Net;
using System.Net.Http.Json;

namespace EmployeeManagement.Tests.Integration;

/// <summary>
/// Request-flow integration tests. Each test states what it protects.
/// The class shares one in-memory database, so tests use unique data and never depend on run order.
/// </summary>
public class EmployeeApiIntegrationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public EmployeeApiIntegrationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    // Protects: the endpoint is not public (authentication is wired into the real pipeline).
    [Fact]
    public async Task GetEmployees_WithoutToken_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/employees");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // Protects: login issues a token and bad credentials are rejected with ProblemDetails.
    [Fact]
    public async Task Login_ValidAndInvalidCredentials_ReturnTokenOr401()
    {
        var client = _factory.CreateClient();

        var ok = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = ApiFactory.AdminPassword });
        var bad = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "wrong" });

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False(string.IsNullOrEmpty((await ok.ReadJsonAsync()).GetProperty("accessToken").GetString()));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Equal("application/problem+json", bad.Content.Headers.ContentType?.MediaType);
    }

    // Protects: non-admins only ever see active employees (resource-based rule), and the list is paged.
    [Fact]
    public async Task GetEmployees_AsUser_ReturnsOnlyActiveSeededEmployees()
    {
        var client = await _factory.AsUserAsync();

        var response = await client.GetAsync("/api/employees?pageSize=50");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.All(body.GetProperty("items").EnumerateArray(), e => Assert.True(e.GetProperty("isActive").GetBoolean()));
        Assert.True(body.GetProperty("totalCount").GetInt32() >= 3);
    }

    // Protects: the happy path through every layer (controller -> service -> repository -> database -> Location header).
    [Fact]
    public async Task CreateEmployee_AsAdmin_Returns201AndEmployeeCanBeFetched()
    {
        var client = await _factory.AsAdminAsync();

        var created = await client.PostAsJsonAsync("/api/employees", NewEmployee("create.flow@example.com"));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);

        var fetched = await client.GetAsync(created.Headers.Location);
        var body = await fetched.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        Assert.Equal("create.flow@example.com", body.GetProperty("email").GetString());
        Assert.Equal("Engineering", body.GetProperty("departmentName").GetString());
    }

    // Protects: authorization (403) is distinct from authentication (401).
    [Fact]
    public async Task CreateEmployee_AsNormalUser_Returns403()
    {
        var client = await _factory.AsUserAsync();

        var response = await client.PostAsJsonAsync("/api/employees", NewEmployee("forbidden@example.com"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // Protects: [ApiController] model validation produces a 400 with a per-field error list.
    [Fact]
    public async Task CreateEmployee_InvalidBody_Returns400WithFieldErrors()
    {
        var client = await _factory.AsAdminAsync();

        var response = await client.PostAsJsonAsync("/api/employees", NewEmployee("not-an-email"));
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.GetProperty("errors").TryGetProperty("Email", out _));
    }

    // Protects: business rule with the substituted clock. "Today" is frozen for the whole test, so "tomorrow" is always in the future.
    [Fact]
    public async Task CreateEmployee_HireDateAfterFrozenToday_Returns400()
    {
        var client = await _factory.AsAdminAsync();
        var tomorrow = _factory.Clock.Today.AddDays(1);

        var response = await client.PostAsJsonAsync("/api/employees", NewEmployee("future@example.com", hireDate: tomorrow));
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.GetProperty("errors").TryGetProperty("HireDate", out _));
    }

    // Protects: the unique-email rule is case-insensitive and maps to 409 (regression test from Week 2).
    [Fact]
    public async Task CreateEmployee_DuplicateEmailDifferentCase_Returns409()
    {
        var client = await _factory.AsAdminAsync();

        var first = await client.PostAsJsonAsync("/api/employees", NewEmployee("dup.case@example.com"));
        var second = await client.PostAsJsonAsync("/api/employees", NewEmployee("DUP.CASE@example.com"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    // Protects: missing resources return a ProblemDetails 404 carrying correlation data for support.
    [Fact]
    public async Task GetEmployeeById_Unknown_Returns404ProblemDetailsWithCorrelationId()
    {
        var client = await _factory.AsUserAsync();

        var response = await client.GetAsync("/api/employees/9999");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("/api/employees/9999", body.GetProperty("instance").GetString());
        Assert.Equal(
            response.Headers.GetValues("X-Correlation-ID").Single(),
            body.GetProperty("correlationId").GetString());
    }

    // Protects: delete -> 204, then the record is really gone (404), proving persistence through SaveChanges.
    [Fact]
    public async Task DeleteEmployee_AsAdmin_Returns204ThenNotFound()
    {
        var client = await _factory.AsAdminAsync();
        var created = await client.PostAsJsonAsync("/api/employees", NewEmployee("to.delete@example.com"));

        var deleted = await client.DeleteAsync(created.Headers.Location);
        var after = await client.GetAsync(created.Headers.Location);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    // Protects: paging is stable and predictable (explicit sort + Id tie-breaker): page 1 and page 2 never overlap.
    [Fact]
    public async Task GetEmployees_ConsecutivePages_DoNotOverlapAndAreOrdered()
    {
        var client = await _factory.AsAdminAsync();

        var page1 = await (await client.GetAsync("/api/employees?sortBy=email&page=1&pageSize=2")).ReadJsonAsync();
        var page2 = await (await client.GetAsync("/api/employees?sortBy=email&page=2&pageSize=2")).ReadJsonAsync();

        var ids1 = page1.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToList();
        var ids2 = page2.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToList();
        var emails = page1.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("email").GetString()!).ToList();

        Assert.Equal(2, ids1.Count);
        Assert.Empty(ids1.Intersect(ids2));
        Assert.Equal(emails.OrderBy(e => e, StringComparer.Ordinal).ToList(), emails);
    }

    // Protects (regression for code-review finding #1): an absurdly large page number returns an EMPTY page.
    // Before the fix, (page - 1) * pageSize overflowed int, wrapped negative and returned the first page again.
    [Fact]
    public async Task GetEmployees_HugePageNumber_ReturnsEmptyPage()
    {
        var client = await _factory.AsAdminAsync();

        var response = await client.GetAsync($"/api/employees?page={int.MaxValue}&pageSize=50");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(body.GetProperty("items").EnumerateArray());
    }

    private static object NewEmployee(string email, DateOnly? hireDate = null) => new
    {
        firstName = "Test",
        lastName = "Person",
        email,
        hireDate = (hireDate ?? new DateOnly(2026, 1, 10)).ToString("yyyy-MM-dd"),
        salary = 50000,
        departmentId = 1
    };
}
