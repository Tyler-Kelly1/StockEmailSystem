# StockEmailSystem — Agent Memory & Workspace Instructions

## Project Overview
**StockEmailSystem** is a horizontally scalable **.NET 10** distributed platform (`net10.0` in [Directory.Build.props](./Directory.Build.props); long-term `net11.0` target noted in [Standards.md](./Standards.md)) paired with a **Vue 3 + Vuetify 3 + TypeScript** subscriber SPA (`frontend/`) that orchestrates scheduled, customizable stock market, sentiment, and market-intelligence digest emails.

Under the **implemented V3 architecture** ([diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio), [architecture.md](./architecture.md) §8, [frontend_architecture.md](./frontend_architecture.md)):
- **Web Tier (behind Nginx same-origin ingress)**: `frontend/` (Vue 3 + Vuetify 3 + in-memory Pinia SPA) + **`StockEmailSystem.WebApi`** (`UserConfigService` + `JobFactory`, ASP.NET Core Identity `HttpOnly` sliding cookies, PostgreSQL Data Protection keys, Dual CSRF `X-CSRF: 1` + `X-XSRF-TOKEN`, atomic batch `Confirm` saves, public web catalog tables).
- **PostgreSQL Tier (Sole Shared State Boundary)**: Stores Identity + `data_protection_keys`, `users`, normalized `services` + `service_allowed_sources` + `datasources`, web-only `public_services` + `public_datasources`, `users_jobs` + selections, `UNLOGGED` two-layer caches (`raw_data_cache`, `data_combination_cache`) guarded by non-blocking atomic **`PG LOCK GATE`** leases (`PENDING | READY | FAILED`), durable webhook runs (`in_flight_webhook_runs`, `webhook_job_waiters`), durable `email_queue` (`UQ_email_queue_job_slot`), and Hangfire storage.
- **Isolated Pipeline Control Plane (`StockEmailSystem.ControlPlane`)**: Hosts Hangfire Server (`"control-plane"` queue) & Dashboard (`/hangfire`), `Scheduler` (`15,45 * * * *` ET T-15m job fan-out), `Cache Control .NET` (`*/10 * * * *` UTC batched TTL/MIME cleanup), `WebhookTimeoutReaperJob`, authenticated `/api/webhooks/apify` (constant-time `X-Apify-Webhook-Secret`, fail-closed in Production), and `StockEmailSystem.EmailDelivery` (`EmailQueue .NET` + `Release Gate` + `TokenBucketRateLimiter` + singleton `IAmazonSimpleEmailServiceV2` — **the ONLY host with AWS SES credentials/SDK**).
- **Stateless Worker Pool (`StockEmailSystem.JobWorker`, `1..N` replicas)**: Lean .NET Generic Host (`"job-workers"` queue, zero HTTP endpoints, zero AWS SES SDK/credentials) executing `1 Job Service = 1 Job = 1 Email` via `DataBuilder` (`JobServiceWorker`), `DataService` (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient`, `DeepSeekSummarizerClient` with graceful degradation), and stateless `EmailFactory` (`MimeDigestBuilder`) writing rendered MIME directly to `public.email_queue`.

Refer to [architecture.md](./architecture.md), [diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio), [frontend_architecture.md](./frontend_architecture.md), [theme.md](./theme.md), and [FurtureWork.md](./FurtureWork.md) for authoritative system documentation.

---

## Core Technology Stack
- **Runtime & SDK**: .NET 10 (`net10.0` in `Directory.Build.props`; long-term `net11.0` target in [Standards.md](./Standards.md))
- **Frontend SPA**: **Vue 3 + Vuetify 3 + TypeScript + Pinia (in-memory only)** (`frontend/`) built via Vite and served behind same-origin **Nginx** (`deploy/nginx/nginx.conf`)
- **Solution Format**: Multi-host distributed `.NET` solution (`StockEmailSystem.slnx`) managed via `Directory.Build.props` and Central Package Management (`Directory.Packages.props`)
- **Scheduling & Queueing**: **Hangfire** (`Hangfire.PostgreSql`, `Hangfire.AspNetCore`) backed by **PostgreSQL** with two isolated queues:
  - `"control-plane"` (`StockEmailSystem.ControlPlane`): `StartSlotJobsJob` (`15,45 * * * *` ET T-15m job fan-out), `ReleaseSlotEmailsJob` (`0,30 * * * *` ET release gate), `CacheClearerJob` (`*/10 * * * *` UTC batched TTL/MIME cleanup), `WebhookTimeoutReaperJob`, plus manual **Run Now** slot triggers (`00:00`–`23:30` ET).
  - `"job-workers"` (`StockEmailSystem.JobWorker`, `1..N` replicas): Executes `1 Job Service = 1 Job = 1 Email` via `IJobServiceWorker`.
- **Distributed Caching & Coordination (`IDistributedDataCache` -> `PostgresDataSourceCache`)**: PostgreSQL `UNLOGGED` two-layer caches (`raw_data_cache`, `data_combination_cache`) guarded by non-blocking atomic **`PG LOCK GATE`** leases (`PENDING | READY | FAILED` with `locked_until` and short failure cooldowns):
  - Raw per-source JSON/normalized payloads keyed per `(dataSource, service, date + 30-min ET timeSlot)`
  - Combination LLM reports keyed per `(service, canonical sorted [sources], date + 30-min ET timeSlot, promptVersionHash)` with `is_degraded` partial-failure flag (10-minute retryable TTL)
- **External Integrations (Hard-Typed `IDataSourceClient` Implementations + LLM API)**:
  - **Databento** (`DatabentoClient`): Stock price ingestion (`ohlcv-1d`)
  - **ApifySentiment** (`ApifyClient`): Sentiment scraping (`UsesWebhook = true`) via durable `in_flight_webhook_runs` + `webhook_job_waiters` (authenticated `/api/webhooks/apify` via isolated `webhook-ingress`, plus polling fallback)
  - **ArbitraryDataClient** (Mock source): Returns JSON wrapping `"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source"` and flows through the pipeline like a standard data source
  - **LLM API** (**DeepSeek**): Full-context synthesis inside `DataService` combining the master financial analyst prompt with only the selected sources' `appsettings`-injected payload-reading prompts
- **Email Construction & Delivery**:
  - **Stateless Rendering (`StockEmailSystem.EmailFactory`)**: Pure **MimeKit** (`MimeDigestBuilder`) with zero AWS SDK references; workers write complete MIME payloads into durable `public.email_queue` (`UQ_email_queue_job_slot`).
  - **Centralized Dispatch (`StockEmailSystem.EmailDelivery`)**: Hosted exclusively in `StockEmailSystem.ControlPlane` with `ReleaseGateService`, `SesTokenBucketRateLimiter`, singleton `IAmazonSimpleEmailServiceV2`, and local `.eml` output writer.
- **Web Auth & Config (`StockEmailSystem.WebApi` + `StockEmailSystem.UserConfig`)**: ASP.NET Core Identity `HttpOnly` sliding cookies, PostgreSQL Data Protection keys (`data_protection_keys`), Dual CSRF (`X-CSRF: 1` + `X-XSRF-TOKEN`), atomic batch `Confirm` digest saves (`JobFactoryService`), and web-only `public_services` / `public_datasources` catalogs.
- **Data Access**: Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`), squashed `InitialV3Schema` baseline migration
- **Logging & API**: Serilog, ASP.NET Core OpenAPI + Swagger UI
- **Testing**: xUnit, FluentAssertions, NSubstitute, Testcontainers (`postgres:17-alpine`), Vitest (`frontend/`)

---

## Architectural Guardrails (V3 Distributed Multi-Host)
All backend code resides under `src/` and `tests/`, and the SPA under `frontend/`, following [diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio):

1. **`StockEmailSystem.Domain`**:
   - Zero external package dependencies.
   - Shared Entities (`User`, `ServiceCatalogItem`, `ServiceAllowedSource`, `DataSourceInfo`, `PublicServiceCatalog`, `PublicDataSourceCatalog`, `UserJob`, `UserSelectedService`, `UserSelectedSource`, `RawDataCacheEntry`, `CombinationCacheEntry`, `InFlightWebhookRun`, `WebhookJobWaiter`, `EmailQueueItem`), Value Objects (`TickerSymbol`, `ServiceName`, `TriggerTimeSlot`), `IDataSourceClient` contracts/models, `IDistributedDataCache`, `IWebhookRunStore`, `IEmailQueueRepository`, `IPublicCatalogRepository`, `IJobServiceWorker`, `IReleaseGateService`, `ICacheControlService`, and `Result<T>`.
2. **`StockEmailSystem.Infrastructure`**:
   - PostgreSQL EF Core `StockEmailDbContext` (`IdentityDbContext` + `IDataProtectionKeyContext`), `InitialV3Schema`, repositories, `PostgresDataSourceCache` (`PG LOCK GATE`), `PostgresWebhookRunStore`, `EmailQueueRepository`, `PublicCatalogRepository`, and shared `Hosting/HostBootstrapExtensions.cs` (`includeSesCredentials: false` by default).
3. **`StockEmailSystem.DataService`**:
   - Hard-typed `IDataSourceClient` implementations (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient`), `DataRequestRouter`, `DeepSeekSummarizerClient`, `DataServiceResolver` (raw `PG LOCK GATE` + graceful degradation), `WebhookCompletionProcessor`, `ApifyWebhookEndpoints` (constant-time `X-Apify-Webhook-Secret`, fail-closed in Production), and durable `ApifyWebhookPollingService`.
4. **`StockEmailSystem.DataBuilder`**:
   - Stateless `JobServiceWorker` (`1 Job = 1 Email`): reads user job selections, resolves combination reports via `IDistributedDataCache` / `DataServiceResolver`, renders MIME via `IMimeDigestBuilder`, and writes directly to `public.email_queue`.
5. **`StockEmailSystem.EmailFactory` & `StockEmailSystem.EmailDelivery`**:
   - `EmailFactory`: Pure MimeKit renderer (`MimeDigestBuilder` + `FileSystemEmailWriter`). **Must NOT reference `AWSSDK.SimpleEmailV2`.**
   - `EmailDelivery`: `ReleaseGateService` + `SesTokenBucketRateLimiter` + singleton `IAmazonSimpleEmailServiceV2`. **Referenced ONLY by `StockEmailSystem.ControlPlane` (and UnitTests).**
6. **`StockEmailSystem.Scheduler`, `StockEmailSystem.ControlPlane`, & `StockEmailSystem.JobWorker`**:
   - `Scheduler`: `StartSlotJobsJob` (`15,45 * * * *` ET), `ReleaseSlotEmailsJob` (`0,30 * * * *` ET), `CacheClearerJob` / `CacheControlService`, `WebhookTimeoutReaperJob`, `HangfireJobEnqueuer`.
   - `ControlPlane`: Isolated ops/pipeline host (`"control-plane"` Hangfire queue, `/hangfire`, `/api/webhooks/apify`, manual slot triggers, `EmailDelivery` — ONLY host with AWS SES credentials).
   - `JobWorker`: Lean .NET Generic Host (`"job-workers"` Hangfire queue, zero HTTP endpoints, zero AWS SES SDK/credentials), horizontally scalable (`1..N`).
7. **`StockEmailSystem.UserConfig`, `StockEmailSystem.WebApi`, & `frontend/`**:
   - `UserConfig` & `WebApi`: `/api/auth/*`, `/api/account/*`, `/api/catalog/*`, `/api/digest/jobs*`, `/api/history` with Identity sliding cookies, Postgres Data Protection keys, Dual CSRF, and atomic batch `Confirm` writes. **Do NOT expose internal `services` CRUD endpoints.**
   - `frontend/`: Vue 3 + Vuetify 3 + strict TS + in-memory Pinia SPA (zero `localStorage`/`sessionStorage`), served behind same-origin Nginx (`deploy/nginx/nginx.conf`).

---

## C# & .NET Coding Conventions
- **Spelling & Naming**: Always use standard linguistically correct spelling across identifiers, schema, and docs (`ApifySentiment`, `ArbitraryDataClient`, `PostgreSQL`, `Databento`, etc.).
- **Service Naming Convention**: Services use detailed `<TARGET>_<KIND>` uppercase snake-case identifiers (`NVDA_TICKER`, `MSFT_TICKER`, `MARKET_EARNINGS`, `TEST_MOCK`). Do not encode data source names into service names (e.g., use `NVDA_TICKER` + an earnings source, never `NVDA_EARNINGS`).
- **Initial Seed Scope (Test DB)**: Seed only `NVDA_TICKER`, `MSFT_TICKER`, and `TEST_MOCK` in `services`, with default test job at `08:00` ET. Leave `datasources.costPerRequest` null/blank for now.
- **Nullable Reference Types**: `<Nullable>enable</Nullable>` and `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` are enforced solution-wide.
- **Dependency Injection & Settings ([Standards.md](./Standards.md))**:
  - Share cross-module functionality and state exclusively via DI and interface abstractions.
  - Inject connection strings, API keys, data source `EndpointURL`s, `UsesWebhook` flags, and per-source payload-reading `LLM Summary Prompt`s via `appsettings.test.json` and `appsettings.production.json` (both git-ignored) bound to strongly-typed `IOptions<T>`.
- **Async/Await**:
  - Suffix all async methods with `Async` and always accept/forward `CancellationToken`.
  - Never block on async code (`.Result`, `.Wait()`, `.GetAwaiter().GetResult()`).
- **Financial & Time Precision**:
  - Always use `decimal` for stock prices, volume-weighted metrics, `costPerRequest`, and percentage changes. Never use `float` or `double`.
  - Store scheduled job trigger times as 24-hour ET (`America/New_York`) 30-minute slots (`:00` and `:30` only). Store runtime timestamps in UTC (`DateTimeOffset`) and convert to `America/New_York` (ET) at scheduling/slot matching and rendering boundaries.
- **Immutability & Canonical Cache Keys**:
  - Prefer `record` or `record struct` for DTOs, cache payloads, and webhook payloads.
  - Raw cache keys: `(dataSource, service, date + 30-min ET slot)`.
  - Combination LLM report keys: `(service, canonical sorted [sources], date + 30-min ET slot)` (+ prompt hash).
- **Error Handling & Idempotency**:
  - Prefer `Result<T>` for expected domain/validation errors (including rejecting illegal `user_selected_sources` against `service_allowed_sources` and newly adding inactive `public_services`).
  - Ensure WebHook handlers (`UsesWebhook = true`), `PG LOCK GATE` leases, `email_queue` (`UQ_email_queue_job_slot`), and Amazon SES dispatchers are **idempotent**.
- **Package Management**:
  - Pin all NuGet package versions centrally in `Directory.Packages.props`.

---

## Common Commands
```powershell
# Restore & build full V3 solution
dotnet restore StockEmailSystem.slnx
dotnet build StockEmailSystem.slnx --configuration Debug

# Run unit tests & real-PostgreSQL (Testcontainers) integration tests
dotnet test tests/StockEmailSystem.UnitTests
dotnet test tests/StockEmailSystem.IntegrationTests

# Frontend (Vue 3 + Vuetify 3 + TypeScript)
cd frontend
npm run type-check
npm run test:unit
npm run build

# Local Dev PostgreSQL (port 5433) + EF Core migrations
docker compose up -d
dotnet ef database update --project src/StockEmailSystem.Infrastructure

# Full V3 Multi-Container Stack (Nginx/FE, WebApi, ControlPlane, WebhookIngress, 2x JobWorkers, Postgres)
docker compose -f docker-compose.v3.yml up --build --scale job-worker=2
```

---

## Agent Memory Workflow
When making significant architectural or structural changes:
1. Check [diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio) and update [architecture.md](./architecture.md) if modules, data flows, or setup requirements change.
2. Keep `AGENTS.md` and `Agent.md` synchronized with active build/test commands, domain invariants, and module boundaries.
3. Place domain-specific or subsystem-specific rules in `.agents/rules/*.md`.
