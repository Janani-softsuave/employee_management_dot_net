# Day 14: Pull-request-style code review

Scope: the Week 2 API as inherited at the start of Week 3. Reviewer: author (self-review).
Method: read each layer end to end, then reproduced or reasoned about each concern.
Severity: **High** = incorrect behaviour or security risk, **Medium** = scalability/robustness, **Low** = polish.

| # | Severity | Area | Finding | Status |
|---|---|---|---|---|
| 1 | High | `EmployeeQueryableExtensions.ApplyPaging` | Integer overflow for huge page numbers | **Fixed + regression tests** |
| 2 | Medium | `DepartmentService.GetSummariesAsync` | Loads all employees into memory to aggregate | **Fixed** (Dapper) |
| 3 | Medium | `EmployeeQueryableExtensions.ApplyFilters` | `ToLower().Contains()` cannot use an index | Open, documented |
| 4 | Medium | `EmployeeService.CreateAsync/UpdateAsync` | Check-then-insert race on e-mail | Open, fix proposed |
| 5 | Medium | `AuthController.Login` | No rate limiting | Open, documented |
| 6 | Low | `Program.cs` | No health checks / correlation id / hardening headers | **Fixed** (Day 13) |

## 1. Paging overflow (the defect fixed with a regression test)

**Where:** `ApplyPaging` computed `Skip((page - 1) * parameters.PageSize)` in `int`.

**Problem:** `page` is client-controlled and was only clamped from below. `GET /api/employees?page=2147483647&pageSize=50`
makes `(2147483646 * 50)` overflow `int` and wrap to a negative number. A negative `Skip` is treated as zero, so the API
silently returned the **first page** for a page far beyond the end instead of an empty page. Clients that loop
"until an empty page" would never terminate.

**Reproduction (before the fix):** the new tests failed:
`ApplyPaging_HugePageNumber_ReturnsEmptyPageInsteadOfOverflowing` and
`GetEmployees_HugePageNumber_ReturnsEmptyPage`.

**Fix:**
```csharp
var skip = (long)(page - 1) * parameters.PageSize;
return query.Skip((int)Math.Min(skip, int.MaxValue)).Take(parameters.PageSize);
```

**Proof:** with the fix temporarily reverted both tests fail; with the fix they pass. The full suite passes
(see [TestResults.md](TestResults.md)).

## 2. In-memory aggregation

**Problem:** the summary endpoint pulled every employee row and grouped in C#; cost grows with headcount.
**Fix:** a parameterized Dapper `GROUP BY` query behind `IDepartmentSummaryReader`.
Detail and before/after table: [DataAccessAndPerformance.md](DataAccessAndPerformance.md).

## 3. Non-sargable search

`LOWER(col) LIKE '%term%'` scans the table; `ToLower()` is also unnecessary under SQL Server's default
case-insensitive collation. Fine for hundreds of rows, a risk for hundreds of thousands.
**Suggested fix:** drop `ToLower()`, and either use a prefix search (`StartsWith`, sargable) or a SQL Server
full-text index. Not changed now because it alters search behaviour (substring to prefix) and needs a product decision.

## 4. Check-then-insert race

`EnsureEmailIsUniqueAsync` queries, then `SaveChanges` inserts. Two simultaneous requests can both pass the check;
the second hits the unique index and throws `DbUpdateException`, which the middleware reports as **500** rather than
**409**. Data integrity is safe (the index is the real guard); the response code is wrong.
**Suggested fix:** catch `DbUpdateException` around `SaveChangesAsync` in `UnitOfWork` (or the service), detect the unique
violation (SQL Server error 2601/2627) and throw `ConflictException`. Needs a SQL Server-specific test, so left as a
documented follow-up.

## 5. Login brute force

Nothing limits attempts per client. **Suggested fix:** `AddRateLimiter` fixed-window limit on
`/api/auth/login` plus account lockout once a real user store exists. Not enabled because it would also throttle the
integration tests that log in repeatedly.

## 6. Operability gaps (fixed)

No liveness/readiness endpoints, no correlation id, no response hardening headers. Added in Day 13:
see [ProductionReadiness.md](ProductionReadiness.md).

## Things done well

* Dependencies point inward; controllers contain no business logic or try/catch.
* DTOs everywhere, entities never exposed; validation at two levels (shape and business rules).
* One central error format (`ProblemDetails`) with `traceId`.
* `AsNoTracking` on reads, `Include` instead of N+1, stable sort with an `Id` tie-breaker.
* JWT secret kept out of source control, fails fast when missing.
* Constant-time password comparison.
