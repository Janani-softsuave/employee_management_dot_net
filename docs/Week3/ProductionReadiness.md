# Day 13: Operational README

## Configuration

| Setting | Source | Notes |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `appsettings.json`; override with env var `ConnectionStrings__DefaultConnection` | LocalDB by default; use a real SQL Server in other environments |
| `Jwt:Key` | **user-secrets** (dev) or env var `Jwt__Key` | Never committed. App refuses to start if missing or under 32 characters |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:ExpiryMinutes` | `appsettings.json` | Not secret |
| `DemoUsers` | `appsettings.Development.json` only | Throwaway dev credentials; replace with a real user store before production |
| `Logging:*` | `appsettings.json` (JSON console) / `appsettings.Development.json` (readable console) | See below |

Secrets belong in a secret store (user-secrets locally; Key Vault / environment variables / CI secrets
elsewhere), never in the repository, never in logs, never in health responses.

## Health endpoints

| Endpoint | Meaning | Checks | Auth |
|---|---|---|---|
| `GET /health/live` | The process is running | none | anonymous |
| `GET /health/ready` | The app can serve traffic | database (`AppDbContext` can connect) | anonymous |

Responses: `200` + `Healthy`, or `503` + `Unhealthy` when a check fails.

```json
{ "status": "Healthy", "totalDurationMs": 54, "checks": [ { "name": "database", "status": "Healthy" } ] }
```

Only names and statuses are returned; exception text and connection strings stay in the logs.
Use *live* for "restart me if this fails" and *ready* for "stop sending me traffic if this fails" (Kubernetes
`livenessProbe` / `readinessProbe`, load balancer health probe).

## Logging

* Console logging is **JSON** outside Development (one JSON object per line, scopes included), so a log
  platform can index fields. Development uses the readable single-line format.
* **Correlation id:** `CorrelationIdMiddleware` is the first middleware. It reuses a safe incoming
  `X-Correlation-ID` (1 to 64 chars of `A-Z a-z 0-9 . _ -`) or generates one, puts it in a logging scope (so every
  log line of the request has `CorrelationId`), returns it in the response header, and adds `correlationId` to
  error `ProblemDetails`. A user can quote the id from an error and support can find every related log line.
* Structured messages use named placeholders: `LogInformation("Created employee {EmployeeId}", id)`.
* Request logging records method, path, status and duration only, never bodies, headers or tokens.
* Failed logins log the username, never the password.

**Logs vs traces:** logs are discrete events (what happened); traces follow one request across services with
timing (where the time went). Here a correlation id gives log-level correlation inside one service; with several
services you would add distributed tracing (OpenTelemetry), which also propagates a trace id.

## API hardening in place

* JWT validation of issuer, audience, lifetime and signature; roles/policies; 401 vs 403.
* Security headers on every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`,
  `Referrer-Policy: no-referrer`; `Cache-Control: no-store` on `/api`; HSTS outside Development.
* Model validation and typed query parameters; parameterized SQL.
* Generic 500 body with a `traceId`/`correlationId`; details only in logs.

## Resilience for outbound HTTP (concepts)

This API makes no outbound HTTP calls. If it did (e.g. a payroll service): use `IHttpClientFactory`; set a timeout;
retry only idempotent calls with exponential backoff and jitter; add a circuit breaker so a failing dependency
is not hammered; pass the cancellation token; log the correlation id on outgoing requests; expose the dependency
as a *ready* health check. (`Microsoft.Extensions.Http.Resilience` provides these policies.)

## Build and test pipeline

`.github/workflows/ci.yml`: checkout, `setup-dotnet` from `global.json`, `dotnet restore`, `dotnet build -c Release`,
`dotnet test` (TRX results uploaded as an artifact). Locally the same steps are:

```bash
dotnet restore
dotnet build --configuration Release
dotnet test  --configuration Release
```

Integration tests use in-memory SQLite and supply their own JWT key, so the pipeline needs no database or secrets.
Deployment path (documented, not automated): publish with `dotnet publish -c Release`, set `Jwt__Key` and
`ConnectionStrings__DefaultConnection` as environment variables, apply migrations with
`dotnet ef database update` (or generate a script with `dotnet ef migrations script`) as a deployment step, then
point the platform's probes at `/health/live` and `/health/ready`.

## How to debug an API that does not respond

1. `GET /health/live`: if it fails the process is down or unreachable (check the host, port, firewall).
2. `GET /health/ready`: if 503, a dependency (database) is failing; read the `database` check in the logs.
3. Take the `X-Correlation-ID` from a failing request and filter the logs for it.
4. Look for the last `ExceptionHandlingMiddleware` warning/error and the slowest `responded ... in N ms` lines.
5. Check configuration (missing `Jwt:Key` stops start-up with an explicit message).

## Known risks

* No rate limiting or lockout on `POST /api/auth/login` (brute force). Add ASP.NET Core rate limiting.
* Demo users and plain-text passwords exist only in Development configuration; there is no registration, hashing
  store or refresh token.
* No optimistic concurrency token on employees (last write wins).
* Uniqueness of e-mail is checked then inserted; a concurrent duplicate hits the unique index and surfaces as a 500
  instead of 409 (see [CodeReview.md](CodeReview.md) #4).
* Health check covers the database only; no disk/memory/dependency checks.
* Logs go to the console only; shipping them to a platform is a deployment concern.
