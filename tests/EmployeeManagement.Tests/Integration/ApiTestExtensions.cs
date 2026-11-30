using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace EmployeeManagement.Tests.Integration;

public static class ApiTestExtensions
{
    public static async Task<HttpClient> AsAdminAsync(this ApiFactory factory) =>
        await factory.AsAsync("admin", ApiFactory.AdminPassword);

    public static async Task<HttpClient> AsUserAsync(this ApiFactory factory) =>
        await factory.AsAsync("user", ApiFactory.UserPassword);

    public static async Task<HttpClient> AsAsync(this ApiFactory factory, string username, string password)
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        response.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("accessToken").GetString();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }
}
