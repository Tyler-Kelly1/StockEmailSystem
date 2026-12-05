# .NET Engineering & Testing Standards

## 1. Solution & Project Configuration
- **Core Standards ([Standards.md](../../Standards.md))**:
  - **Dependency Injection (DI) is King**: Always share functionality or state across modules/components via Dependency Injection using interface abstractions (interface injection).
  - **Environment Configuration (`appsettings.test.json` & `appsettings.production.json`)**: Store and inject database connection sources, API keys, external data source `EndpointURL`s, `UsesWebhook` flags, and per-source payload-reading `LLM Summary Prompt`s via `appsettings.test.json` and `appsettings.production.json` (bound to strongly-typed `IOptions<T>` classes via DI). Both files are git-ignored to prevent leaking secrets.
- **Centralized Build Properties (`Directory.Build.props`)**:
  - `TargetFramework`: `net10.0` (`Standards.md` specifies long-term `net11.0`)
  - `ImplicitUsings`: `enable`
  - `Nullable`: `enable`
  - `TreatWarningsAsErrors`: `true`
  - `EnforceCodeStyleInBuild`: `true`
- **Central Package Management (`Directory.Packages.props`)**:
  - `<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>`
  - All `<PackageReference Include="..." />` in `.csproj` files must omit the `Version` attribute.

## 2. V3 Multi-Host & Background Processing Guidelines
- **Module & Host Boundaries ([diagrams/StockMailSystemV3.drawio](../../diagrams/StockMailSystemV3.drawio))**:
  - Core libraries (`Domain`, `Infrastructure`, `DataService`, `DataBuilder`, `EmailFactory`, `EmailDelivery`, `Scheduler`, `UserConfig`) register services via module extension methods (`AddInfrastructureModule()`, `AddDataServiceModule()`, etc.) and communicate via `StockEmailSystem.Domain` interfaces.
  - Three focused hosts: `StockEmailSystem.WebApi` (user web API), `StockEmailSystem.ControlPlane` (Hangfire control-plane, webhooks, `EmailDelivery`), and `StockEmailSystem.JobWorker` (stateless worker pool, zero HTTP endpoints).
  - **AWS SES Least Privilege**: `AWSSDK.SimpleEmailV2` and AWS SES environment variables (`includeSesCredentials: true`) are allowed **ONLY** in `StockEmailSystem.EmailDelivery`, `StockEmailSystem.ControlPlane` (and `UnitTests`). Never reference them in `EmailFactory`, `JobWorker`, `WebApi`, or `UserConfig`.
  - **Hard-Typed Pluggable `IDataSourceClient`s**: Register all hard-typed `IDataSourceClient` implementations (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient`) in DI so `DataRequestRouter` routes only to legal sources selected in `user_selected_sources`.
- **Hangfire Jobs (`StockEmailSystem.Scheduler`, `ControlPlane`, & `JobWorker`)**:
  - `"control-plane"` queue runs `StartSlotJobsJob` (`15,45 * * * *` ET T-15m prepare window), `ReleaseSlotEmailsJob` (`0,30 * * * *` ET release gate), `CacheClearerJob` (`*/10 * * * *` UTC), `WebhookTimeoutReaperJob`, and manual **Run Now** slot triggers (`00:00`–`23:30` ET).
  - `"job-workers"` queue runs `IJobServiceWorker.ExecuteUserJobAsync` across `1..N` `JobWorker` replicas (`1 Job = 1 Email`).
  - Keep Hangfire job arguments small and serializable (`Guid jobId`, `DateOnly etDate`, `string timeSlot`), and make all jobs idempotent/re-entrant.
- **API, Security & Webhooks (`WebApi`, `UserConfig`, & `ControlPlane`)**:
  - Keep Minimal API endpoints thin; never expose internal `services` CRUD endpoints via `WebApi`.
  - Enforce Dual CSRF (`X-CSRF: 1` + `X-XSRF-TOKEN`) on all mutating `WebApi` routes and return JSON `401`/`403` (never `302`).
  - Authenticate `POST /api/webhooks/apify` with constant-time `X-Apify-Webhook-Secret` (fail-closed in Production) and isolate it behind `deploy/nginx/webhook-ingress.conf`.
- **Resilience & HTTP Clients**:
  - Register typed HTTP clients for external `IDataSourceClient`s (`DatabentoClient`, `ApifyClient`) and the **LLM API** (`DeepSeekSummarizerClient`) via `IHttpClientFactory` with transient retry/resilience handling.
- **Email Construction & Delivery (`EmailFactory` & `EmailDelivery`)**:
  - `EmailFactory` constructs multipart HTML + Plain-Text `MimeMessage` payloads via **MimeKit** with zero AWS dependencies.
  - `EmailDelivery` dispatches queued MIME payloads through `ReleaseGateService`, `SesTokenBucketRateLimiter`, and singleton `IAmazonSimpleEmailServiceV2` (or local `.eml` writer in test mode).

## 3. Data Access & Distributed PostgreSQL Caching (`IDistributedDataCache`)
- **PostgreSQL (EF Core)**:
  - Keep `Domain` entities free of EF Core attributes; use `IEntityTypeConfiguration<T>` in `Infrastructure/Persistence/Configurations/`.
  - Use `.AsNoTracking()` on all read-only queries.
  - Explicitly configure `decimal` precision (`HasPrecision(18, 6)`).
- **Distributed PostgreSQL Cache (`PostgresDataSourceCache`, `UNLOGGED` tables)**:
  - Guard `raw_data_cache` and `data_combination_cache` with non-blocking atomic **`PG LOCK GATE`** leases (`PENDING | READY | FAILED` + `locked_until`). Never hold open DB transactions across external HTTP, LLM, or webhook calls.
  - Use deterministic, canonical keys:
    - Raw source data: `(data_source, service, et_date, time_slot)`
    - Combination LLM report: `(service, canonical sorted [sources], et_date, time_slot, prompt_hash)` with `is_degraded` partial-failure flag (10-minute retryable TTL).

## 4. Testing Conventions
- **Naming**: `MethodName_StateUnderTest_ExpectedBehavior`.
- **Structure**: Arrange / Act / Assert (AAA).
- **Libraries**:
  - Backend: `xUnit`, `FluentAssertions`, `NSubstitute`, `Testcontainers.PostgreSql` (`postgres:17-alpine`)
  - Frontend: `Vitest`, `@vue/test-utils`, `vue-tsc`
