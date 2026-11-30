using EmployeeManagement.Application.DTOs.Departments;
using EmployeeManagement.Application.Exceptions;
using EmployeeManagement.Application.Interfaces;
using EmployeeManagement.Application.Services;
using EmployeeManagement.Domain.Entities;
using EmployeeManagement.Tests.Builders;
using EmployeeManagement.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace EmployeeManagement.Tests.Services;

public class DepartmentServiceTests
{
    private readonly FakeDepartmentRepository _departments = new();
    private readonly FakeEmployeeRepository _employees;
    private readonly IDepartmentSummaryReader _summaryReader = Substitute.For<IDepartmentSummaryReader>();
    private readonly DepartmentService _sut;

    public DepartmentServiceTests()
    {
        _employees = new FakeEmployeeRepository { Departments = _departments };
        _departments.EmployeeRepository = _employees;

        _sut = new DepartmentService(
            _departments,
            _summaryReader,
            new FakeUnitOfWork(),
            NullLogger<DepartmentService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_NewName_ReturnsDepartmentWithGeneratedId()
    {

        var result = await _sut.CreateAsync(new CreateDepartmentDto { Name = "  Legal ", Description = "Contracts" });

        Assert.Equal("Legal", result.Name);
        Assert.True(result.Id > 0);
    }

    [Fact]
    public async Task CreateAsync_DuplicateNameIgnoringCase_ThrowsConflictException()
    {

        await _sut.CreateAsync(new CreateDepartmentDto { Name = "Legal" });

        await Assert.ThrowsAsync<ConflictException>(
            () => _sut.CreateAsync(new CreateDepartmentDto { Name = "LEGAL" }));
    }

    [Fact]
    public async Task DeleteAsync_DepartmentHasEmployees_ThrowsConflictException()
    {

        _departments.Departments.Add(new Department { Id = 1, Name = "Engineering" });
        _employees.Employees.Add(TestData.Employee(id: 1, departmentId: 1));

        await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteAsync(1));
        Assert.Single(_departments.Departments);
    }

    [Fact]
    public async Task DeleteAsync_EmptyDepartment_RemovesIt()
    {

        _departments.Departments.Add(new Department { Id = 1, Name = "Engineering" });

        await _sut.DeleteAsync(1);

        Assert.Empty(_departments.Departments);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownId_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByIdAsync(404));
    }

    [Fact]
    public async Task GetSummariesAsync_DelegatesToReaderWithMinSalaryFilter()
    {
        // A mock (NSubstitute) is used here because we want to verify the interaction:
        // the service must pass the filter through and return exactly what the reader produced.
        IReadOnlyList<DepartmentSummaryDto> expected = [new DepartmentSummaryDto(1, "Engineering", 2, 150m)];
        _summaryReader.GetSummariesAsync(50m, Arg.Any<CancellationToken>()).Returns(expected);

        var summaries = await _sut.GetSummariesAsync(50m);

        Assert.Same(expected, summaries);
        await _summaryReader.Received(1).GetSummariesAsync(50m, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSummariesAsync_NegativeMinSalary_ThrowsValidationAndNeverQueries()
    {
        await Assert.ThrowsAsync<BusinessValidationException>(() => _sut.GetSummariesAsync(-1m));

        await _summaryReader.DidNotReceiveWithAnyArgs().GetSummariesAsync(default, default);
    }

    [Fact]
    public async Task GetSummariesAsync_NoEmployees_ReturnsEmptyList()
    {
        _summaryReader.GetSummariesAsync(null, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<DepartmentSummaryDto>());

        var summaries = await _sut.GetSummariesAsync();

        Assert.Empty(summaries);
    }
}
