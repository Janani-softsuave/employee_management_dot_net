# Day 11: Integration tests and mocking

## Unit vs integration

| | Unit test | Integration test |
|---|---|---|
| Scope | One class; collaborators are fakes/mocks | The real pipeline: routing, middleware, auth, model binding, controller, service, EF Core/Dapper |
| Finds | Logic bugs | Wiring bugs: wrong middleware order, missing `[Authorize]`, bad DI registration, broken SQL |
| Speed | Milliseconds | Hundreds of ms (host start-up) |
| Brittle when | Over-mocked (tests the mock) | Shared state, real clocks, real network, order dependence |

## How the tests boot the API

`Integration/ApiFactory.cs` derives from `WebApplicationFactory<Program>` (`Program` is exposed with
`public partial class Program;`). It starts the real application in memory and substitutes two dependencies:

| Dependency | Substitute | Kind | Rationale |
|---|---|---|---|
| SQL Server (LocalDB) | In-memory SQLite, schema built from the EF model (`EnsureCreated`) | **Fake** (working lightweight implementation) | Tests need no installed server and run on any CI agent. The same `AppDbContext` model, relationships and seed data are used. |
| `IDateTimeProvider` | `FakeDateTimeProvider` frozen when the factory is created | **Stub** (canned value) | The hire-date rule ("not in the future") becomes repeatable: "tomorrow" is always after "today". It is frozen at *now*, not at a past date, because JWT lifetime is validated against the real clock. A clock in the past made every token already expired (found and fixed while writing the tests). |
| A failing downstream service | `AlwaysUnhealthyCheck` registered as a health check | **Stub** | Proves `/health/ready` returns 503 when a dependency is down, which cannot be triggered safely against real infrastructure. |

Also set by the factory: environment `Testing` (skips the Development-only `Database.Migrate()`, because the
migrations target SQL Server), `Jwt:Key` and demo users via in-memory settings (no secret in the repo).

**Mock vs stub vs fake.** A *fake* has real behaviour (in-memory repository, SQLite). A *stub* returns canned
answers to steer the code. A *mock* additionally lets the test assert on interactions (`Received`,
`DidNotReceive`). `Services/EmployeeServiceMockTests.cs` uses NSubstitute for the case where a mock is the right
tool: proving that a rejected request never calls `AddAsync` or `SaveChangesAsync`.

## What each integration test protects

`Integration/EmployeeApiIntegrationTests.cs`

| Test | Protects |
|---|---|
| `GetEmployees_WithoutToken_Returns401` | Endpoints are not public |
| `Login_ValidAndInvalidCredentials_ReturnTokenOr401` | Login issues a token; bad credentials give a ProblemDetails 401 |
| `GetEmployees_AsUser_ReturnsOnlyActiveSeededEmployees` | Non-admins never see inactive employees; list is paged |
| `CreateEmployee_AsAdmin_Returns201AndEmployeeCanBeFetched` | Full happy path through every layer, Location header works |
| `CreateEmployee_AsNormalUser_Returns403` | 403 (forbidden) is different from 401 (unauthenticated) |
| `CreateEmployee_InvalidBody_Returns400WithFieldErrors` | Model validation gives a per-field error list |
| `CreateEmployee_HireDateAfterFrozenToday_Returns400` | Business rule, made deterministic by the substituted clock |
| `CreateEmployee_DuplicateEmailDifferentCase_Returns409` | Case-insensitive unique email (Week 2 regression) |
| `GetEmployeeById_Unknown_Returns404ProblemDetailsWithCorrelationId` | Not-found shape and correlation id in the body match the response header |
| `DeleteEmployee_AsAdmin_Returns204ThenNotFound` | Delete really persists |
| `GetEmployees_ConsecutivePages_DoNotOverlapAndAreOrdered` | Predictable paging order |
| `GetEmployees_HugePageNumber_ReturnsEmptyPage` | Regression for review finding #1 |

`Integration/OperationsIntegrationTests.cs`

| Test | Protects |
|---|---|
| `HealthLive_Anonymous_Returns200` | Liveness needs no token |
| `HealthReady_DatabaseUp_ReturnsHealthyWithDatabaseCheck` | Readiness runs the database check and exposes only names/statuses |
| `HealthReady_DependencyFails_Returns503` | Failing dependency makes readiness 503 and no internal detail leaks |
| `CorrelationId_SafeIsEchoed_UnsafeIsReplaced` | Correlation id reuse and log-forging defence |
| `Responses_IncludeSecurityHeaders` | Hardening headers on every response |
| `DepartmentSummary_Dapper_AggregatesActiveEmployeesInSql` | Dapper SQL joins/groups/averages correctly |
| `DepartmentSummary_MinSalaryParameter_FiltersRows` | The SQL parameter is applied |
| `DepartmentSummary_SqlInjectionAttempt_Returns400AndTablesSurvive` | Hostile input is data, never SQL |
| `DepartmentSummary_NegativeMinSalary_Returns400` | Business validation on the new parameter |

## What makes an integration test brittle (and what was done about it)

* Real clock or random data: the clock is frozen; tests create their own unique e-mails.
* Shared mutable database: one fresh in-memory database per test class; no test depends on another's data.
* Real network/server: none used.
* Asserting on whole response bodies: tests assert on status codes and the few fields that matter.

## Known limitation

SQLite is not SQL Server. The Dapper SQL is written to run on both (`CAST(... AS REAL)`, `= 1` for booleans), and
the same endpoints were also verified by hand against LocalDB (see [TestResults.md](TestResults.md)), but
provider-specific behaviour (collation, decimal handling) is only covered by that manual check.
