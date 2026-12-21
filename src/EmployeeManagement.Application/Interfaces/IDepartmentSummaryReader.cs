using EmployeeManagement.Application.DTOs.Departments;

namespace EmployeeManagement.Application.Interfaces;

/// <summary>
/// Read-only reporting query. Implemented with Dapper so the aggregation runs in SQL
/// instead of loading every employee into memory.
/// </summary>
public interface IDepartmentSummaryReader
{
    Task<IReadOnlyList<DepartmentSummaryDto>> GetSummariesAsync(
        decimal? minSalary, CancellationToken cancellationToken = default);
}
