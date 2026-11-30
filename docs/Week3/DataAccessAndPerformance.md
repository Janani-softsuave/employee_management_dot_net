# Day 12: Data access and performance

## EF Core vs Dapper in this project

| | EF Core (used for CRUD) | Dapper (used for the summary report) |
|---|---|---|
| Style | LINQ -> SQL, change tracking, migrations | Hand-written SQL -> objects |
| Strength | Productivity, relationships, migrations, safe by default | Full control of SQL, very little overhead, great for read-only reports |
| Cost | Query translation overhead; easy to write inefficient LINQ | You own the SQL and its provider differences; no change tracking |
| Used here for | Create/update/delete and the paged employee list | `GET /api/departments/summary` (aggregation) |

Both share one `AppDbContext` connection per request (`Database.GetDbConnection()`), so there is one connection
lifetime and one scope.

**When to choose Dapper:** read-heavy reporting/aggregation, queries EF translates poorly, hot paths where
measured overhead matters. **When not to:** ordinary writes with relationships and change tracking.

## The parameterized Dapper query

`Infrastructure/Persistence/Repositories/DapperDepartmentSummaryReader.cs`

```sql
SELECT d.Id AS DepartmentId, d.Name AS DepartmentName, COUNT(e.Id) AS EmployeeCount,
       CAST(AVG(e.Salary) AS REAL) AS AverageSalary
FROM Departments d
INNER JOIN Employees e ON e.DepartmentId = d.Id
WHERE e.IsActive = 1
  AND (@MinSalary IS NULL OR CAST(e.Salary AS REAL) >= @MinSalary)
GROUP BY d.Id, d.Name
ORDER BY d.Name
```

**How SQL injection is prevented.** `@MinSalary` is a *parameter*: the database receives the value separately from
the SQL text, so it can never be interpreted as SQL. Rules followed: never build SQL with string concatenation or
interpolation; bind every value; accept typed input (`decimal?`, so `0;DROP TABLE...` fails model binding with
400 before reaching the data layer). Test: `DepartmentSummary_SqlInjectionAttempt_Returns400AndTablesSurvive`.

Async and cancellation: `CommandDefinition(..., cancellationToken)` flows the request's token into the query.

## Before / after: performance risk identified and fixed

**Risk (before).** `DepartmentService.GetSummariesAsync` called `GetAllWithDepartmentAsync`, which loaded
**every employee row with its department** into memory, then did `Where/GroupBy/Average` in C#.

| | Before | After |
|---|---|---|
| Rows transferred from DB | All employees (N) | One row per department (D, here 2) |
| Memory | O(N) entities + tracking-free copies | O(D) |
| Where grouping happens | App server (LINQ-to-Objects) | Database (`GROUP BY`) with its indexes |
| Growth behaviour | Gets slower and heavier with every hire | Scales with number of departments |
| Filter by salary | Not possible without loading all | `@MinSalary` evaluated in SQL |

Evidence: with 4 seeded employees the difference is invisible; with 100,000 employees the old version
transfers 100,000 rows to return 3 numbers. The new query returns the same JSON (verified:
`[{"departmentId":1,"departmentName":"Engineering","employeeCount":2,"averageSalary":78500}, ...]` on LocalDB).

## Pagination with predictable ordering

`GET /api/employees?sortBy=&descending=&page=&pageSize=`

* `pageSize` is clamped to 1..50 (a client cannot request 1,000,000 rows).
* Every sort ends with `.ThenBy(e => e.Id)`. Without a unique tie-breaker, rows with equal sort values can swap
  places between requests, so a row could appear on two pages or none.
* `COUNT` and the page query share the same filter (`ApplyFilters`) and the page query uses `Skip/Take`.
* Reads use `AsNoTracking()`, and `Include(Department)` loads the department in the same SQL (no N+1).
* Defect found in review and fixed: `(page - 1) * pageSize` overflowed `int` for huge pages (see
  [CodeReview.md](CodeReview.md) #1).

## Other review notes (not changed)

* `ApplyFilters` search uses `ToLower().Contains(...)`, which becomes `LOWER(col) LIKE '%term%'`. A leading
  wildcard cannot use an index, so it scans the table. SQL Server's default collation is already
  case-insensitive, so `ToLower()` is unnecessary. For large tables use a full-text index or a prefix search.
* Index review: `Email` has a unique index (supports `EmailExistsAsync`); `DepartmentId` has the FK index.
  `IsActive` is low-selectivity and does not need its own index.

## Caching fundamentals (and why none was added)

Cache when data is read often, changes rarely and slightly stale data is acceptable (the department summary
is a candidate: `IMemoryCache` with a 1-minute expiry, invalidated on employee writes). It was **not** added:
there is no measured problem, and a cache adds invalidation bugs, memory use and stale-data questions. Rule:
measure first (logs show request duration per call), optimize second. This is "avoiding premature optimization".

## How to investigate a slow endpoint

1. Find it in the logs: `HTTP GET /api/... responded 200 in 1840 ms` (request logging middleware) and filter by `CorrelationId`.
2. Turn on EF command logging (`Microsoft.EntityFrameworkCore.Database.Command` = `Information`) to see the SQL and its duration.
3. Look for N+1 (many similar queries), missing `AsNoTracking`, unbounded result sets, leading-wildcard `LIKE`.
4. Run the SQL in SSMS with the actual execution plan; add/adjust an index; re-measure.
