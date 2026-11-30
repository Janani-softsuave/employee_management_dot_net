using EmployeeManagement.Application.Interfaces;
using EmployeeManagement.Infrastructure.Persistence;
using EmployeeManagement.Tests.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EmployeeManagement.Tests.Integration;

/// <summary>
/// Boots the real API (routing, middleware, auth, controllers, services, EF Core, Dapper) in memory.
/// Two external dependencies are substituted so tests are fast and deterministic:
///  1. the SQL Server database  -> in-memory SQLite (a fake; same EF model, no server needed, also works in CI)
///  2. <see cref="IDateTimeProvider"/> -> a frozen clock (a stub; hire-date and token-expiry rules become repeatable)
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string TestJwtKey = "integration-tests-only-signing-key-0123456789";
    public const string AdminPassword = "Admin@12345";
    public const string UserPassword = "User@12345";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly Action<IServiceCollection>? _extraServices;

    // xUnit class fixtures need exactly one public constructor; the overload below is for custom variants.
    public ApiFactory() : this(null)
    {
    }

    internal ApiFactory(Action<IServiceCollection>? extraServices)
    {
        _extraServices = extraServices;
        _connection.Open();
    }

    /// <summary>
    /// A clock frozen at the moment the factory is created. It must be "now", not an arbitrary past date:
    /// JWT lifetime is validated against the real system clock, so a token minted with a clock in the past
    /// would already be expired. Frozen means "today" cannot change mid-test (no midnight flakiness).
    /// </summary>
    public FakeDateTimeProvider Clock { get; } = new() { UtcNow = DateTime.UtcNow };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" skips the Development-only Database.Migrate() (the migrations target SQL Server).
        builder.UseEnvironment("Testing");

        builder.UseSetting("Jwt:Key", TestJwtKey);
        builder.UseSetting("DemoUsers:Users:0:Username", "admin");
        builder.UseSetting("DemoUsers:Users:0:Password", AdminPassword);
        builder.UseSetting("DemoUsers:Users:0:Role", "Admin");
        builder.UseSetting("DemoUsers:Users:1:Username", "user");
        builder.UseSetting("DemoUsers:Users:1:Password", UserPassword);
        builder.UseSetting("DemoUsers:Users:1:Role", "User");

        builder.ConfigureLogging(logging => logging.ClearProviders());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));

            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(Clock);

            _extraServices?.Invoke(services);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        // Creates the schema from the EF model and applies the HasData seed (3 departments, 4 employees).
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();

        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
