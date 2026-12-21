# Five-minute architecture presentation

## 0:00 The problem (30 s)
An Employee & Department Management REST API: CRUD, filtering/sorting/paging, JWT login with Admin and User roles,
SQL Server persistence. Goals: maintainable layers, safe by default, testable, diagnosable in production.

## 0:30 The structure (60 s)

```
Api  ──►  Application  ──►  Domain
 └──────►  Infrastructure ──►  Application, Domain
```

* **Domain:** entities only (`Employee`, `Department`), no dependencies.
* **Application:** DTOs, service interfaces and implementations (business rules), repository *interfaces*,
  exceptions, mapping. Defines what it needs; knows nothing about EF Core or HTTP.
* **Infrastructure:** implements those interfaces: EF Core `DbContext`, repositories, Dapper reader, JWT token service.
* **Api:** controllers, middleware, auth wiring, `Program.cs` (the only place that sees every layer).

Why: dependency inversion. Business rules can be unit-tested with fakes; the database can change without touching
services.

## 1:30 One request, end to end (90 s)
`POST /api/employees` as admin:

1. `CorrelationIdMiddleware` assigns/reuses an id and opens a logging scope.
2. `ExceptionHandlingMiddleware` wraps everything below in try/catch.
3. `RequestLoggingMiddleware` times the request.
4. Security headers; HTTPS; authentication reads the JWT; authorization checks the `AdminOnly` policy
   (401 if no/invalid token, 403 if wrong role).
5. Model binding + data-annotation validation of `CreateEmployeeDto` (400).
6. `EmployeeService`: hire date not in the future, department exists, e-mail unique (400 / 409).
7. Repository adds, `UnitOfWork.SaveChangesAsync` writes once.
8. `201 Created` with a `Location` header. Any exception becomes `ProblemDetails` with `traceId` + `correlationId`.

## 3:00 Quality and operations (60 s)
* **Tests:** unit (fakes + NSubstitute mocks), Dapper tests on in-memory SQLite, and `WebApplicationFactory`
  integration tests through the whole pipeline. CI builds and tests on every push.
* **Operations:** `/health/live`, `/health/ready` (database), JSON structured logs, correlation ids, hardening headers.
* **Performance:** Dapper `GROUP BY` for the report, `AsNoTracking`, `Include`, stable paging, page size cap.

## 4:00 Trade-offs and what changes if requirements grow (60 s)

| Decision | Chosen | Alternative | Why / when to revisit |
|---|---|---|---|
| Layers | 4 projects | One project with folders | Clear boundaries and compile-time dependency rules; heavier for a tiny app |
| Repository + UnitOfWork over EF | Yes | Use `DbContext` directly | Testable seams; but EF already is a repository/UoW, so this is partly redundant. Keep if swapping/mocking matters |
| Exceptions for expected failures | Yes | Result pattern | Simple controllers and one mapping point; exceptions cost more and hide control flow at scale |
| EF Core + Dapper | Both | EF only | Dapper only where SQL control pays off (reporting) |
| Data annotations | Yes | FluentValidation | Fewer dependencies; FluentValidation if rules get conditional/complex |
| Manual mapping | Yes | AutoMapper | Explicit, searchable, no magic; verbose for many DTOs |
| Demo users in config | Dev only | Identity / external IdP | Replace with a user store or OIDC provider before real users |

If it grew: add caching for hot read endpoints, optimistic concurrency, rate limiting, refresh tokens/IdP,
distributed tracing, a read replica or CQRS for reporting, and a message queue for async side effects (e.g. e-mail).

## 5:00 Q&A prompts
Request flow? Why DI and what are the lifetimes? 401 vs 403? Where would a slow endpoint show up and how would
you find it? What does the integration suite substitute and why?
