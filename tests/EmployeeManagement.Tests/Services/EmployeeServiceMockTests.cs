using EmployeeManagement.Application.Exceptions;
using EmployeeManagement.Application.Interfaces;
using EmployeeManagement.Application.Services;
using EmployeeManagement.Domain.Entities;
using EmployeeManagement.Tests.Builders;
using EmployeeManagement.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace EmployeeManagement.Tests.Services;

/// <summary>
/// Mock vs stub vs fake, shown on one service:
///  * FAKE  - FakeEmployeeRepository elsewhere: a working in-memory implementation.
///  * STUB  - the .Returns(...) calls below: canned answers so the test can steer the code path.
///  * MOCK  - the .Received()/.DidNotReceive() calls: we assert on the INTERACTION (was it called?).
/// Mocks are the right tool for "this side effect must NOT happen" (no save after a rejected request).
/// </summary>
public class EmployeeServiceMockTests
{
    private readonly IEmployeeRepository _employees = Substitute.For<IEmployeeRepository>();
    private readonly IDepartmentRepository _departments = Substitute.For<IDepartmentRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly EmployeeService _sut;

    public EmployeeServiceMockTests()
    {
        _sut = new EmployeeService(
            _employees, _departments, _unitOfWork, new FakeDateTimeProvider(), NullLogger<EmployeeService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_EmailAlreadyUsed_NeverAddsOrSaves()
    {
        _departments.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(new Department { Id = 1, Name = "Engineering" });
        _employees.EmailExistsAsync("new.hire@example.com", null, Arg.Any<CancellationToken>()).Returns(true);

        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateAsync(TestData.CreateEmployeeDto()));

        await _employees.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CreateAsync_UnknownDepartment_FailsBeforeCheckingEmail()
    {
        _departments.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns((Department?)null);

        await Assert.ThrowsAsync<BusinessValidationException>(() => _sut.CreateAsync(TestData.CreateEmployeeDto()));

        await _employees.DidNotReceiveWithAnyArgs().EmailExistsAsync(default!, default, default);
    }

    [Fact]
    public async Task DeleteAsync_UnknownEmployee_ThrowsNotFoundAndNeverSaves()
    {
        _employees.GetByIdAsync(77, Arg.Any<CancellationToken>()).Returns((Employee?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(77));

        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }
}
