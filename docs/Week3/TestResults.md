# Week 3 build and test evidence

Recorded 2026-11-28T04:58Z on branch `week3-testing-production-readiness`, .NET SDK 10.0.403.

## dotnet build --no-incremental
```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

## dotnet test
```
Passed!  - Failed:     0, Passed:   194, Skipped:     0, Total:   194, Duration: 3 s - EmployeeManagement.Tests.dll (net10.0)
```

## Tests per area (passed)
```
      4 Authentication.AuthServiceTests
      4 Authentication.ConfiguredUserStoreTests
      3 Authentication.TokenServiceTests
     14 Controllers.AuthorizationRulesTests
      5 Controllers.EmployeesControllerTests
     12 Integration.EmployeeApiIntegrationTests
      9 Integration.OperationsIntegrationTests
     10 Middleware.CorrelationIdMiddlewareTests
      6 Middleware.ExceptionHandlingMiddlewareTests
      4 Persistence.DapperDepartmentSummaryReaderTests
     15 Persistence.EmployeeQueryableExtensionsTests
      8 Services.DepartmentServiceTests
      3 Services.EmployeeServiceMockTests
     17 Services.EmployeeServiceTests
     26 Week1.ConsoleAppTests
     26 Week1.EmployeeLinqQueriesTests
      3 Week1.EmployeeRegistryTests
     25 Week1.LeetCodeTests
```

## Regression proof (paging overflow)
With the fix in `ApplyPaging` temporarily reverted, `ApplyPaging_HugePageNumber_ReturnsEmptyPageInsteadOfOverflowing`
and `GetEmployees_HugePageNumber_ReturnsEmptyPage` both **failed**; with the fix restored both **pass**.

## Manual verification against the real database (SQL Server LocalDB, Development)
The API was started with `dotnet run` (env var `Jwt__Key`) and called with curl:

```
GET /health/live   -> 200  X-Correlation-ID: <generated>  X-Content-Type-Options: nosniff  X-Frame-Options: DENY
GET /health/ready  -> 200  {"status":"Healthy","totalDurationMs":54,"checks":[{"name":"database","status":"Healthy"}]}
                           (request sent with X-Correlation-ID: demo-123 -> echoed back)
GET /api/departments/summary
  -> [{"departmentId":1,"departmentName":"Engineering","employeeCount":2,"averageSalary":78500},
      {"departmentId":2,"departmentName":"Human Resources","employeeCount":1,"averageSalary":64000}]
GET /api/departments/summary?minSalary=80000
  -> [{"departmentId":1,"departmentName":"Engineering","employeeCount":1,"averageSalary":85000}]
GET /api/employees/9999
  -> 404 {"title":"Resource not found","status":404,"detail":"Employee with id '9999' was not found.",
          "instance":"/api/employees/9999","traceId":"...","correlationId":"..."}
```

This confirms the Dapper SQL also runs on SQL Server (the automated tests use SQLite).
Not re-run after the last cosmetic change (logging scope now a message template); the automated suite was.
