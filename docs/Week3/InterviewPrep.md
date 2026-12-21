# Week 3 interview preparation (answers tied to this project)

**Unit vs integration test?** Unit: one class, collaborators replaced; fast, finds logic bugs
(`EmployeeServiceTests`). Integration: the real pipeline in-process; finds wiring bugs
(`EmployeeApiIntegrationTests`: auth, validation, JSON, SQL).

**When to mock a dependency?** When it is slow, non-deterministic or has side effects (database, clock, network),
or when you must assert an interaction ("no save on conflict"). Do not mock what you own and can run cheaply, and
do not assert on incidental calls (brittle).

**Mock vs stub vs fake?** Stub: canned answers. Mock: stub plus verification of calls. Fake: lightweight working
implementation (in-memory repository, SQLite). All three appear in `tests/`.

**What makes an integration test brittle?** Shared state, real time/network, order dependence, asserting whole
payloads. Mitigations are listed in [IntegrationTests.md](IntegrationTests.md).

**When would you choose Dapper?** Read-only reports/aggregations or hot paths where hand-tuned SQL matters;
keep EF Core for writes and relationships.

**How do you prevent SQL injection?** Parameters, never string-built SQL; typed inputs; least-privilege DB account.
(`@MinSalary` in `DapperDepartmentSummaryReader`.)

**How do you investigate a slow endpoint?** Request duration logs, EF command logging for SQL, look for N+1,
unbounded results, non-sargable filters; check the execution plan; fix; re-measure.

**How do you debug an API that does not respond?** Liveness, readiness, then logs by correlation id, then config.
Steps in [ProductionReadiness.md](ProductionReadiness.md).

**Logs vs traces?** Logs are events; traces follow one request across services with timing. A correlation id is
the minimal bridge between them.

**Where should secrets live?** Outside source control: user-secrets locally, environment variables / a secret
manager in deployment; never in logs or health responses.

**Walk through your request flow.** See [ArchitecturePresentation.md](ArchitecturePresentation.md).

**One performance issue you fixed?** Summary report loaded all employees into memory; replaced by a SQL `GROUP BY`
via Dapper (rows transferred drop from N to the number of departments).

**One SOLID principle in your code?** Dependency inversion: `EmployeeService` depends on `IEmployeeRepository`
(owned by Application), implemented by Infrastructure; that is why tests can swap in fakes and mocks.

**How would the design change if requirements grew?** See the "if it grew" list in the presentation notes.
