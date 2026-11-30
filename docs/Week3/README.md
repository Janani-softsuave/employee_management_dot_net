# Week 3 submission map

Week 3 adds the quality layer to the Week 2 API: integration tests and mocking, data-access and performance,
production readiness, and a review/defence package. Capstone domain: Employee & Department Management.

| Day | Checklist item | Location |
|-----|----------------|----------|
| 11 | Integration tests, 3+ scenarios with `WebApplicationFactory` | `tests/EmployeeManagement.Tests/Integration/` (21 tests) |
| 11 | Mocked or substituted external dependency, with rationale | `Integration/ApiFactory.cs` (database + clock substituted), `Services/EmployeeServiceMockTests.cs` (NSubstitute mocks); rationale in [IntegrationTests.md](IntegrationTests.md) |
| 11 | What each test protects | comments on every test, summarized in [IntegrationTests.md](IntegrationTests.md) |
| 11 | Earlier unit tests still passing | [TestResults.md](TestResults.md) |
| 12 | Parameterized Dapper query | `Infrastructure/Persistence/Repositories/DapperDepartmentSummaryReader.cs`, endpoint `GET /api/departments/summary?minSalary=` |
| 12 | EF Core vs Dapper comparison | [DataAccessAndPerformance.md](DataAccessAndPerformance.md) |
| 12 | Unit tests for data-service behaviour without a live DB | `Services/DepartmentServiceTests.cs`, `Persistence/DapperDepartmentSummaryReaderTests.cs` (in-memory SQLite) |
| 12 | Pagination endpoint with predictable ordering | `GET /api/employees` (`ApplySorting` always ends in `ThenBy(Id)`) |
| 12 | Before/after performance note | [DataAccessAndPerformance.md](DataAccessAndPerformance.md) |
| 13 | Structured logs + health endpoint | `Middleware/CorrelationIdMiddleware.cs`, JSON console logging in `appsettings.json`, `/health/live` and `/health/ready` |
| 13 | Unit tests for operational logic | `Middleware/CorrelationIdMiddlewareTests.cs`, `Integration/OperationsIntegrationTests.cs` |
| 13 | CI pipeline file | `.github/workflows/ci.yml` |
| 13 | Operational README | [ProductionReadiness.md](ProductionReadiness.md) |
| 14 | Pull-request-style code review (3+ findings) | [CodeReview.md](CodeReview.md) |
| 14 | Defect fix + regression test | finding #1 in [CodeReview.md](CodeReview.md); `ApplyPaging_HugePageNumber_...` and `GetEmployees_HugePageNumber_...` |
| 14 | Unit-test run recorded | [TestResults.md](TestResults.md) |
| 14 | Five-minute architecture presentation + trade-offs | [ArchitecturePresentation.md](ArchitecturePresentation.md) |
| 15 | Final README, API docs, DB setup, results, limitations | root `README.md`, [TestResults.md](TestResults.md) |
| 15 | Interview preparation | [InterviewPrep.md](InterviewPrep.md) |

Mentor-owned items that cannot be pre-filled by the trainee: the *injected* Day 14 defect, the Day 15 live demo
and the interview scorecard. Finding #1 in the review was found by reading the code and stands in for the
defect-fix workflow (find, reproduce with a failing test, fix, prove the test now passes).
