using System.Globalization;
using Dapper;
using EmployeeManagement.Application.DTOs.Departments;
using EmployeeManagement.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EmployeeManagement.Infrastructure.Persistence.Repositories;

public class DapperDepartmentSummaryReader : IDepartmentSummaryReader
{
    // Parameterized SQL: values are sent as parameters (@MinSalary), never concatenated into the text,
    // so user input cannot change the shape of the query (no SQL injection).
    private const string Sql = """
        SELECT d.Id                      AS DepartmentId,
               d.Name                    AS DepartmentName,
               COUNT(e.Id)               AS EmployeeCount,
               CAST(AVG(e.Salary) AS REAL) AS AverageSalary
        FROM Departments d
        INNER JOIN Employees e ON e.DepartmentId = d.Id
        WHERE e.IsActive = 1
          AND (@MinSalary IS NULL OR CAST(e.Salary AS REAL) >= @MinSalary)
        GROUP BY d.Id, d.Name
        ORDER BY d.Name
        """;

    private readonly AppDbContext _context;

    public DapperDepartmentSummaryReader(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<DepartmentSummaryDto>> GetSummariesAsync(
        decimal? minSalary, CancellationToken cancellationToken = default)
    {
        // Reuse the DbContext's connection (same scope, same database, same open/close handling).
        var connection = _context.Database.GetDbConnection();

        var command = new CommandDefinition(
            Sql,
            new { MinSalary = minSalary.HasValue ? (double?)Convert.ToDouble(minSalary.Value, CultureInfo.InvariantCulture) : null },
            cancellationToken: cancellationToken);

        var rows = await connection.QueryAsync<SummaryRow>(command);

        return rows
            .Select(r => new DepartmentSummaryDto(
                r.DepartmentId,
                r.DepartmentName,
                r.EmployeeCount,
                Math.Round((decimal)r.AverageSalary, 2)))
            .ToList();
    }

    private sealed class SummaryRow
    {
        public int DepartmentId { get; set; }

        public string DepartmentName { get; set; } = string.Empty;

        public int EmployeeCount { get; set; }

        public double AverageSalary { get; set; }
    }
}
