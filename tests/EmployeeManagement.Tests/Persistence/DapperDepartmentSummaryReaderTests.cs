using EmployeeManagement.Domain.Entities;
using EmployeeManagement.Infrastructure.Persistence;
using EmployeeManagement.Infrastructure.Persistence.Repositories;
using EmployeeManagement.Tests.Builders;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Tests.Persistence;

/// <summary>
/// Tests the Dapper SQL against a throw-away in-memory SQLite database (no SQL Server needed).
/// </summary>
public sealed class DapperDepartmentSummaryReaderTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _context;

    public DapperDepartmentSummaryReaderTests()
    {
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        // EnsureCreated also inserted the seed data; start from an empty database for exact assertions.
        _context.Employees.RemoveRange(_context.Employees);
        _context.Departments.RemoveRange(_context.Departments);
        _context.SaveChanges();
    }

    [Fact]
    public async Task GetSummariesAsync_GroupsActiveEmployeesAndRoundsAverage()
    {
        Seed();

        var result = await new DapperDepartmentSummaryReader(_context).GetSummariesAsync(null);

        Assert.Collection(
            result,
            a =>
            {
                Assert.Equal("Alpha", a.DepartmentName);
                Assert.Equal(2, a.EmployeeCount);
                Assert.Equal(150m, a.AverageSalary);
            },
            b =>
            {
                Assert.Equal("Beta", b.DepartmentName);
                Assert.Equal(1, b.EmployeeCount);
                Assert.Equal(300.33m, b.AverageSalary);
            });
    }

    [Fact]
    public async Task GetSummariesAsync_MinSalary_ExcludesLowerSalaries()
    {
        Seed();

        var result = await new DapperDepartmentSummaryReader(_context).GetSummariesAsync(250m);

        var only = Assert.Single(result);
        Assert.Equal("Beta", only.DepartmentName);
    }

    [Fact]
    public async Task GetSummariesAsync_DepartmentWithOnlyInactiveEmployees_IsOmitted()
    {
        _context.Departments.Add(new Department { Id = 10, Name = "Ghost" });
        _context.Employees.Add(TestData.Employee(email: "g@x.com", departmentId: 10, isActive: false));
        await _context.SaveChangesAsync();

        var result = await new DapperDepartmentSummaryReader(_context).GetSummariesAsync(null);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetSummariesAsync_CancelledToken_Throws()
    {
        Seed();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new DapperDepartmentSummaryReader(_context).GetSummariesAsync(null, cts.Token));
    }

    private void Seed()
    {
        _context.Departments.AddRange(new Department { Id = 1, Name = "Alpha" }, new Department { Id = 2, Name = "Beta" });
        _context.Employees.AddRange(
            TestData.Employee(email: "a@x.com", departmentId: 1, salary: 100m),
            TestData.Employee(email: "b@x.com", departmentId: 1, salary: 200m),
            TestData.Employee(email: "c@x.com", departmentId: 2, salary: 300.33m),
            TestData.Employee(email: "d@x.com", departmentId: 2, salary: 999m, isActive: false));
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
