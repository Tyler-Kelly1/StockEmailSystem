# StockEmailSystem — Architecture & Setup Guide (V2)

## 1. System Overview

**StockEmailSystem** is a modular monolith built in **.NET** (currently `net10.0` in [Directory.Build.props](./Directory.Build.props); long-term `net11.0` target in [Standards.md](./Standards.md)) that delivers scheduled, customizable, LLM-enriched market, sentiment, and test intelligence digest emails.

The **V2 architecture** (defined in [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio), superseding V1 [diagrams/SystemArchitecture.xml](./diagrams/SystemArchitecture.xml)) uses a **cache-intensive `1st` / `2nd` path pipeline** orchestrated by **Hangfire** and **PostgreSQL**, with an in-memory **`IDataSourceCache`** (Redis deferred to pre-production):

- **PostgreSQL Schema & Granular Scheduling**:
  - `users` (`uuid`, `username`, `email`)
  - `services` (`service`, `acceptsDatabento`, `acceptsApifySentiment`, `acceptsArbitraryDataClient`) — internal/seeded catalog only (**not exposed** in `DBAccessor`)
  - `datasources` (`dataSource`, `costPerRequest` nullable/blank for future internal spending tracking)
  - `users_jobs` (`uuid`, `jobId`, `triggerTimeStamp`) — recurring daily 24-hour **`America/New_York` (ET)** 30-minute slots (`:00` and `:30` only), supporting multiple jobs per user
  - `user_selected_services` (`uuid`, `jobId`, `service`) — services enabled for a specific job (e.g., `NVDA_TICKER`, `MSFT_TICKER`, `TEST_MOCK`)
  - `user_selected_sources` (`uuid`, `jobId`, `service`, `dataSource`) — granular legal data sources enabled per service on that job
- **Hangfire & `Scheduler`**:
  - A recurring Hangfire dispatcher fires **every 30 minutes (ET)**, scanning `users_jobs` for rows matching that `:00` or `:30` 24-hour ET slot.
  - Manual **Run Now** triggers are also exposed for every possible 30-minute ET slot (`00:00`–`23:30`) for on-demand testing (e.g., `08:00`).
- **Path `1st` (Cache Hit)**:
  - **`Scheduler`** checks **`IDataSourceCache`** for `(service, canonical sorted [sources], date + 30-min ET slot)`. When cached, **`DataBuilder`** reads directly from **`IDataSourceCache`** and assembles modular digest blocks.
- **Path `2nd` (Cache Miss, Selective Ingestion & Layered-Prompt Summarization)**:
  1. **`Scheduler`** initializes pending state in **`DataBuilder`** and dispatches missing work to **`DataService`**.
  2. **`DataService`** consolidates **`DataRequestSystem`**, **`Orchestrator`**, and **`NLPService`** (folded directly into `StockEmailSystem.DataService`):
     - **`DataRequestSystem`** routes each request only to its selected hard-typed **`IDataSourceClient`** implementations (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient`).
     - Each `IDataSourceClient` defines `EndpointURL`, JSON data response handling, `appsettings`-injected payload-reading `LLM Summary Prompt`, and `UsesWebhook?`.
  3. Missing raw payloads are fetched (awaiting WebHook callbacks when `UsesWebhook = true`) and cached in **`IDataSourceCache`** per `(dataSource, service, date + 30-min ET slot)`.
  4. **`DataService.NLPService`** combines its **Master Financial Analyst Prompt** with only the selected sources' `appsettings`-injected payload-reading prompts, calls the **LLM API** (DeepSeek) with full raw JSON context, and writes the resulting **combination LLM report** back to **`IDataSourceCache`**.
  5. **`DataService`** emits the completion signal (`CorrelationId`) to **`DataBuilder`**, which pulls the cached reports from **`IDataSourceCache`**.
- **Modular Email Assembly & Delivery**:
  - **`DataBuilder`** builds a modular-block digest payload for the job, and **`EmailFactory` (.NET MimeKit)** renders modular blocks for **Amazon SES** delivery (and/or local `.eml` output).

---

## 2. High-Level Architecture Diagram (V2)

> Source diagram: [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio) (Draw.io)

```mermaid
flowchart TD
    subgraph External["External Data Sources & Contract (Hard-Typed Clients)"]
        Databento["Databento (Stock Prices)"]
        Apify["Apify Sentiment Data"]
        Arbitrary["Arbitrary Data Source<br/>(Mock / Future Sources)"]
        Contract["IDataSourceClient Contract<br/>• EndpointURL<br/>• JSON data response<br/>• LLM Summary Prompt (appsettings)<br/>• UsesWebhook?"]
        LLM["LLM API (DeepSeek)"]
        SES["Email Delivery (Amazon SES)"]

        Databento --> Contract
        Apify -- "WebHook" --> Contract
        Arbitrary --> Contract
    end

    subgraph Storage["Persistence & Cache"]
        Postgres[("Postgres DB<br/>users, services, datasources,<br/>users_jobs, user_selected_services,<br/>user_selected_sources")]
        DataSourceCache(["Data Source Cache (In-Memory; Redis later)<br/>Raw Payloads + Combination LLM Reports"])
    end

    subgraph DotNet["StockEmailSystem (.NET Modular Monolith)"]
        Hangfire{"HangFire Scheduler<br/>(30-min ET Dispatcher + Run-Now Slots)"}
        Scheduler["Scheduler (.NET)"]

        subgraph DataService["DataService (.NET)"]
            DataRequestSystem["DataRequestSystem<br/>• DatabentoClient<br/>• ApifyClient<br/>• ArbitraryDataClient (Mock)"]
            DSOrchestrator["Orchestrator"]
            NLPService["NLPService<br/>(Master Analyst Prompt + Injected Source Prompts)"]
            DSOrchestrator <--> DataRequestSystem
            DSOrchestrator <--> NLPService
        end

        DataBuilder["DataBuilder (.NET)"]
        EmailFactory["EmailFactory (.NET MimeKit)<br/>(Modular Digest Blocks)"]
    end

    Postgres --> Hangfire
    Hangfire --> Scheduler

    %% Source Routing & LLM
    Contract <-->|"Matches Request Source to proper client source"| DataService
    DataService <--> LLM

    %% 1st Path (Cache Hit)
    Scheduler -- "1st" --> DataSourceCache
    Scheduler -- "1st" --> DataBuilder
    DataSourceCache -- "1st" --> DataBuilder

    %% 2nd Path (Cache Miss -> Fetch, Summarize, Cache, Signal)
    Scheduler -- "2nd" --> DataService
    DataService -- "2nd" --> DataSourceCache
    DataService -. "Completion Signal (CorrelationId)" .-> DataBuilder

    %% Email Dispatch
    DataBuilder --> EmailFactory
    EmailFactory --> SES
```

---

## 3. PostgreSQL Schema & Seed Conventions

| Table | Columns | Purpose & Rules |
| :--- | :--- | :--- |
| **`users`** | `uuid` (PK), `username`, `email` | Subscriber identity (`Guid` PK). |
| **`services`** | `service` (PK), `acceptsDatabento`, `acceptsApifySentiment`, `acceptsArbitraryDataClient` | Internal catalog of legal services & source capabilities. **Not exposed via `DBAccessor`**. Naming convention: `<TARGET>_<KIND>` (e.g., `NVDA_TICKER`, `MSFT_TICKER`, `MARKET_EARNINGS`, `TEST_MOCK`). Never create combined names like `NVDA_EARNINGS`. |
| **`datasources`** | `dataSource` (PK), `costPerRequest` (`decimal?`) | Registered data sources (`Databento`, `ApifySentiment`, `ArbitraryDataClient`). `costPerRequest` stays null/blank for now (internal spending tracking later). |
| **`users_jobs`** | `uuid` (FK), `jobId` (PK), `triggerTimeStamp` | Allows multiple recurring daily jobs per user at 24h **ET** 30-min slots (`:00` or `:30`, e.g., `08:00`). |
| **`user_selected_services`** | `uuid`, `jobId`, `service` | Links each user job to enabled `services`. |
| **`user_selected_sources`** | `uuid`, `jobId`, `service`, `dataSource` | Granular per-job, per-service source selection. Validated against `services.accepts*` flags on write. |

**Initial Test Seed**:
- `services`: Seed **only** `NVDA_TICKER`, `MSFT_TICKER`, and `TEST_MOCK`.
- `datasources`: Seed `Databento`, `ApifySentiment`, `ArbitraryDataClient` (`costPerRequest = null`).
- `users` / `users_jobs`: Seed test user with a `08:00` ET job.

---

## 4. Solution Structure (Modular Monolith)

The repository lives in a single `.NET` solution ([StockEmailSystem.slnx](./StockEmailSystem.slnx)) targeting `net10.0` in [Directory.Build.props](./Directory.Build.props).

```text
C:\StockEmailSystem\
├── AGENTS.md                                  # Auto-loaded AI agent instructions & rules
├── Agent.md                                   # AI Agent memory index & ADR log
├── Standards.md                               # Core DI-first, appsettings, and long-term .NET 11 rules
├── architecture.md                            # V2 system architecture & setup documentation
├── diagrams/
│   ├── StockMailSystemV2.drawio               # Authoritative V2 Draw.io architecture diagram
│   └── SystemArchitecture.xml                 # Legacy V1 Draw.io diagram
├── Directory.Build.props                      # Shared MSBuild properties (keep net10.0 for V2)
├── Directory.Packages.props                   # Central NuGet Package Management (CPM)
├── StockEmailSystem.slnx                      # Root .NET Solution file
├── docker-compose.yml                         # Local PostgreSQL container (port 5433)
├── .agents/
│   └── rules/
│       ├── dotnet-standards.md                # C#, EF Core, Hangfire, cache keys, and testing standards
│       └── domain-memory.md                   # V2 module contracts, caching, and domain invariants
├── src/
│   ├── StockEmailSystem.Domain/               # 6-table entities, Value Objects, IDataSourceClient, IDataSourceCache
│   ├── StockEmailSystem.Infrastructure/       # EF Core DbContext, InitialV2Schema migration, repositories, InMemoryDataSourceCache
│   ├── StockEmailSystem.DBAccessor/           # CRUD for users, users_jobs, user_selected_services, user_selected_sources (services hidden)
│   ├── StockEmailSystem.Scheduler/            # 30-min ET Hangfire dispatcher + Run-Now slot triggers + 1st/2nd path routing
│   ├── StockEmailSystem.DataService/          # Consolidated DataRequestSystem + Orchestrator + folded NLPService
│   ├── StockEmailSystem.DataBuilder/          # Combines Path 1st + signaled Path 2nd cache reads into modular digest blocks
│   ├── StockEmailSystem.EmailFactory/         # Modular MimeKit block renderer + Amazon SES v2 / .eml writer
│   └── StockEmailSystem.Api/                  # ASP.NET Core host (Hangfire Server & Dashboard, Swagger, Webhooks, DBAccessor)
└── tests/
    └── StockEmailSystem.UnitTests/            # xUnit + FluentAssertions + NSubstitute unit tests
```

---

## 5. Core Execution Flows (V2)

### 5.1 `IDataSourceClient` & Hard-Typed Clients
- Data sources are hard-typed C# classes managed by admins/developers (adding a new source/service requires a server restart).
- Implemented clients for V2:
  1. `DatabentoClient` (`Databento`, `UsesWebhook = false`)
  2. `ApifyClient` (`ApifySentiment`, `UsesWebhook = true`)
  3. `ArbitraryDataClient` (Mock source, `UsesWebhook = false`) — returns JSON wrapping `"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source"` and runs through LLM summarization and caching like any real source.
- Each `IDataSourceClient` receives its `EndpointURL`, `UsesWebhook`, and payload-reading `LLM Summary Prompt` via `appsettings.test.json` / `appsettings.production.json`.

### 5.2 Layered LLM Prompting
- **`NLPService` Master Prompt**: Defines the financial analyst role, tone, and modular JSON output schema (generalized where applicable across stock-only, multi-source, mock, and market-wide services).
- **Injected Source Prompts**: Only the `LLM Summary Prompt`s for the selected `user_selected_sources` are appended after the master prompt, teaching the LLM how to read each incoming source JSON payload.

### 5.3 Two-Layer In-Memory `IDataSourceCache`
1. **Raw Source Layer**: Keyed per `(dataSource, service, date + 30-min ET timeSlot)` (e.g., `2026-11-15T08:00`). Allows users sharing the same ET slot to reuse raw fetches (e.g., User A selects `NVDA_TICKER` + `[Databento]`, User B selects `NVDA_TICKER` + `[Databento, ApifySentiment]` -> User B reuses `Databento` raw data and fetches only `ApifySentiment`), while `08:30` pulls fresh data.
2. **Combination LLM Report Layer**: Keyed per `(service, canonical sorted [sources], date + 30-min ET timeSlot)` (+ prompt hash), with TTL < 24h (using the shortest contributing source TTL).

### 5.4 Path `1st` vs. Path `2nd` Execution
- **Path `1st` (Hit)**: All requested `(service, [sources], date+slot)` reports exist in `IDataSourceCache` -> `Scheduler` invokes `DataBuilder` -> `DataBuilder` reads reports from `IDataSourceCache` -> `EmailFactory` sends modular email.
- **Path `2nd` (Miss)**: `Scheduler` initializes `DataBuilder` (with any `1st`-path hits) and dispatches missing items to `DataService` -> `DataService` checks raw cache hits, fetches missing legal sources via `DataRequestSystem` (sync or async WebHook), runs `NLPService` with full raw context + selected source prompts, writes raw payloads and combination LLM reports into `IDataSourceCache`, and emits the `CorrelationId` completion signal to `DataBuilder` -> `DataBuilder` pulls resolved reports from `IDataSourceCache` and sends via `EmailFactory`.

---

## 6. Basic Setup Instructions

### 6.1 Prerequisites
- **[.NET 10 SDK](https://dotnet.microsoft.com/download)** (`dotnet --version`; `Directory.Build.props` targets `net10.0`)
- **[Docker Desktop](https://www.docker.com/products/docker-desktop/)** (for local PostgreSQL)
- **EF Core CLI**: `dotnet tool install --global dotnet-ef`

### 6.2 Local Infrastructure & Running
```powershell
# Start PostgreSQL (host port 5433, database stock_email_db_test)
docker compose up -d

# Restore & build
dotnet restore
dotnet build

# Apply EF Core migrations
dotnet ef database update --project src/StockEmailSystem.Infrastructure --startup-project src/StockEmailSystem.Api

# Run unit tests
dotnet test tests/StockEmailSystem.UnitTests

# Start the API host (Hangfire Dashboard at /hangfire, Swagger UI at /swagger)
dotnet run --project src/StockEmailSystem.Api
```

---

## 7. Frontend & User-Facing Web App Architecture (Planned)

> Full specification: [frontend_architecture.md](./frontend_architecture.md) · Theme & Material 3 Tokens: [theme.md](./theme.md) · Flows & Mocks: [UI_Mocks/FEWebAppFlow.drawio](./UI_Mocks/FEWebAppFlow.drawio), [UI_Mocks/UpdateServices.png](./UI_Mocks/UpdateServices.png)

- **Stack & State**: Stateless **Vue 3 + TypeScript + Vuetify 3 + Pinia (in-memory only, no `localStorage`)** SPA built with Vite (same-origin `/api/*` dev proxy).
- **Production Deployment**: **Nginx** serves the **FE Container** at `/` (SPA fallback) and reverse-proxies `/api/*` on the same origin to the **BE Web Container (`UserConfigService` + `JobFactory`)**. The **Main System Service** (Hangfire, webhooks, `DataService`, `DataBuilder`, `EmailFactory`/SES) remains isolated from Nginx ingress, sharing only **PostgreSQL**.
- **Auth & CSRF**: **ASP.NET Core Identity** sliding `HttpOnly` cookies (`CookieSecurePolicy.SameAsRequest` in Dev, `Always` in Prod), PostgreSQL-persisted Data Protection keys for multi-instance scaling, plus dual CSRF protection (`X-CSRF: 1` / `X-Requested-With` custom header + `IAntiforgery` `XSRF-TOKEN` rotated on login/register/logout with `GET /api/auth/csrf` fallback) and `GET /api/auth/me` boot hydration.
- **Service Layer & Public Catalog**: Strict consumer-independent TypeScript services returning a discriminated-union `APIResponse<T>` (`{ success: true, data }` / `{ success: true }` for `void` vs `{ success: false, errorMessage, type }` with `type: 0` for network errors). Backed by planned web-only public catalog tables (`services` with `isActive`, `datasources`, and compatibility map) supporting batch **`Confirm`** saves, real-time dummy-text `Email Preview`, and Vuetify-theme + global-SCSS styling.

---

## 8. V3 Architecture (Implemented — Scalability, PostgreSQL Caching, Web App & Container Topology)

> Authoritative V3 Diagram: [diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio) · Completed Roadmap Checklist: [FurtureWork.md](./FurtureWork.md) · Frontend Spec: [frontend_architecture.md](./frontend_architecture.md)
>
> **Implementation Status**: V3 is **implemented** across `src/` (11 projects across shared libraries + `StockEmailSystem.WebApi`, `StockEmailSystem.ControlPlane`, and `StockEmailSystem.JobWorker`), `frontend/` (Vue 3 + Vuetify 3 + TypeScript SPA), `deploy/` (Dockerfiles, isolated Nginx configs, AWS EC2 Compose templates), `docker-compose.v3.yml`, and `tests/` (`UnitTests` + real-PostgreSQL 17 `IntegrationTests`). Sections 1–6 above remain as historical reference for the retired V2 prototype.

### 8.0 V3 Quick Start & Verification Commands
```powershell
# Build & test full .NET 10 V3 solution
dotnet build StockEmailSystem.slnx --configuration Debug
dotnet test tests/StockEmailSystem.UnitTests
dotnet test tests/StockEmailSystem.IntegrationTests

# Type-check, unit test, and build Vue 3 / Vuetify 3 frontend
cd frontend
npm run type-check
npm run test:unit
npm run build
cd ..

# Apply squashed InitialV3Schema migration to local dev Postgres (port 5433)
docker compose down -v
docker compose up -d
dotnet ef database update --project src/StockEmailSystem.Infrastructure

# Run full V3 multi-container stack locally (Nginx/FE :8080, Webhook Ingress :8090, ControlPlane :5100, 2x JobWorkers)
docker compose -f docker-compose.v3.yml up --build --scale job-worker=2
```

### 8.1 Core V2 → V3 Architectural Shifts
1. **PostgreSQL Replaces In-Memory State (and Supersedes Earlier Redis Deferral)**:
   - Both cache layers (`Public.rawDataCache` and `public.dataCombination`), distributed stampede locks (`PG LOCK GATE`), async webhook run correlation (`in_flight_webhook_runs`), and pre-rendered emails (`public.emailQueue`) move into **PostgreSQL** so workers are stateless and restarts/multiple replicas never drop work.
2. **`1 Job Service = 1 Job = 1 Email` Stateless Worker Model**:
   - Rather than a monolithic `DataBuilder` joining across global in-memory state, `Scheduler` fans out **one Hangfire job per `UserJob`**. Each `Job Service` execution resolves all services/sources for that single job end-to-end and outputs one complete digest email.
3. **Render vs. Deliver Split in `EmailFactory`**:
   - Stateless **MIME rendering** (`MimeDigestBuilder`) moves inside the `Job Service` workers, writing directly to `public.emailQueue`.
   - Stateful **Amazon SES delivery** (`SesV2EmailDeliveryClient`) remains centralized behind `EmailQueue .NET` + `Release Gate` in the pipeline control plane, keeping AWS SES credentials out of workers and allowing centralized SES rate-limit pacing (`MaxSendRate`).
4. **Prepare vs. Release Decoupling (`Email Queue` + `Release Gate`)**:
   - `Public.Jobs` drives two distinct Hangfire triggers: **`"Start Jobs"`** (pre-fetching, LLM synthesis, and MIME rendering ahead of delivery time) and **`"Job Release Time"` → `"Release Job(s) by ID"`** (draining already-rendered rows from `public.emailQueue` through `Release Gate` to Amazon SES at the exact scheduled slot).
5. **User-Facing Web Tier Isolation**:
   - `User Config App` (Vue 3 SPA) + `UserConfigService` + `JobFactory` operate behind Nginx and communicate with the pipeline strictly through **PostgreSQL** (`Public.Users`, `Public.Jobs`, selections, and web catalog tables).

### 8.2 Target V3 End-to-End Flow

```mermaid
flowchart LR
    subgraph WebTier["User-Facing Web Tier (Nginx Same-Origin Ingress)"]
        Browser["Browser (Vue 3 + Vuetify 3 SPA)"]
        Nginx["Nginx Reverse Proxy"]
        FE["FE Container (Static Vue Bundle)"]
        BEWeb["BE Web Container<br/>(UserConfigService + JobFactory)<br/>Atomic Tx: Public.Users + Public.Jobs"]
        Browser --> Nginx
        Nginx -- "/" --> FE
        Nginx -- "/api/*" --> BEWeb
    end

    subgraph Postgres["PostgreSQL Tier (Dedicated DB Host / Container)"]
        UsersDB[("Public.Users & Catalogs<br/>+ Identity & Data Protection Keys")]
        JobsDB[("Public.Jobs<br/>(prepare_at + release_at)")]
        RawCache[("Public.rawDataCache<br/>(PG LOCK GATE)")]
        ComboCache[("public.dataCombination<br/>(PG LOCK GATE)")]
        WebhookDB[("in_flight_webhook_runs")]
        EmailQueueDB[("public.emailQueue<br/>(QUEUED / RELEASE_REQUESTED / SENT)")]
    end

    subgraph PipelineControl["Isolated Pipeline Control Plane"]
        HFStart{"Hangfire<br/>(Start Jobs & Cache Clearer)"}
        Scheduler["Scheduler .NET<br/>(1 Job = 1 Task Fan-Out)"]
        CacheCtrl["Cache Control .NET<br/>(Batched TTL & MIME Cleanup)"]
        EmailQueueSvc["EmailQueue .NET"]
        ReleaseGate(("Release Gate"))
        SES["Amazon SES v2"]
    end

    subgraph Workers["Stateless Job Service Workers (1..N Warm Containers)"]
        DataBuilder["Data Builder .NET"]
        DataService["DataService .NET<br/>(DataRequestSystem + Orchestrator + NLPService)"]
        EmailRender["EmailFactory<br/>(.NET MimeKit Renderer)"]
        DataBuilder <-- "Cache Miss" --> DataService
        DataBuilder --> EmailRender
    end

    BEWeb <--> UsersDB
    BEWeb --> JobsDB

    JobsDB -- "Start Jobs" --> HFStart --> Scheduler
    Scheduler -- "Users Requested Job" --> DataBuilder
    DataBuilder <-- "PG LOCK GATE (Cache Hit)" --> ComboCache
    DataService <-- "PG LOCK GATE (Raw Data Caching)" --> RawCache
    DataService <--> WebhookDB
    EmailRender --> EmailQueueDB

    HFStart <--> CacheCtrl
    CacheCtrl <--> RawCache
    CacheCtrl <--> ComboCache
    CacheCtrl <--> EmailQueueDB

    JobsDB -- "Job Release Time" --> HFStart -- "Release Job(s) by ID" --> ReleaseGate
    EmailQueueDB --> EmailQueueSvc --> ReleaseGate --> SES
```

### 8.3 PostgreSQL Caching, `PG LOCK GATE` & Lifecycle Design
- **Two-Table Cache Split**:
  - `Public.rawDataCache`: keyed by `(data_source, service, et_date, time_slot)`. Owned by `DataService` so different source combinations (e.g., `[Databento]` vs. `[Databento, ApifySentiment]`) reuse raw fetches.
  - `public.dataCombination`: keyed by `(service, canonical_sources_key, et_date, time_slot, prompt_hash)`. Owned by `DataBuilder` (claims `PENDING`, invokes `DataService` on miss, writes `READY`/`FAILED`).
  - Consider `UNLOGGED` tables for both caches to eliminate WAL amplification and boost write throughput (data is ephemeral and recomputable).
- **Non-Blocking `PG LOCK GATE` (`PENDING | FAILED | READY`)**:
  - Never hold PostgreSQL transactions or `pg_advisory_xact_lock` open across external HTTP calls, DeepSeek LLM synthesis, or Apify webhook waits.
  - Use short atomic row transitions (`INSERT ... ON CONFLICT DO NOTHING RETURNING` / conditional `UPDATE`) with a lease timestamp (`locked_until = now() + interval '2 minutes'`) and TTL (`expires_at`).
  - Concurrent waiters poll with jittered backoff (or Postgres `LISTEN/NOTIFY`) until `READY`, `FAILED`, or lease expiration.
  - Add a short `retry_after` cooldown / max-attempt cap on `FAILED` rows so transient upstream 5xx errors do not poison an entire 30-minute ET slot.
- **`Cache Control .NET` + Hangfire Cache Clearer**:
  - Recurring Hangfire job deletes expired rows (`expires_at <= now()`) from `Public.rawDataCache` and `public.dataCombination` in bounded batches (e.g., `LIMIT 1000`), reclaims stale `PENDING` rows (`locked_until < now()`), and strips/prunes rendered MIME payloads from `SENT` rows in `public.emailQueue` after a retention window (e.g., 7–30 days).

### 8.4 `public.emailQueue`, `Release Gate` & Webhook Persistence
- **Durable `public.emailQueue` (Standard Logged Table)**:
  - Stores `job_id`, `user_uuid`, `et_date`, `time_slot`, rendered MIME payload, `release_at_utc`, `status` (`QUEUED | RELEASE_REQUESTED | SENT | FAILED`), and `sent_at_utc`.
  - Enforces a unique constraint on `(job_id, et_date, time_slot)` for strict Amazon SES idempotency across retries and manual Run-Now slots.
- **Late-Arrival Policy at `Release Gate`**:
  - When `Job Release Time` arrives before a slow job finishes entering `public.emailQueue`, `Release Gate` records `RELEASE_REQUESTED` so the job can be dispatched immediately upon completion within a configured grace window or caught on a short sweep.
- **Distributed Webhook Handling**:
  - Replace in-memory `ApifyInFlightRunStore` with a `in_flight_webhook_runs` PostgreSQL table so any node receiving `/api/webhooks/apify` can verify `APIFY_WEBHOOK_SECRET`, write raw payloads to `Public.rawDataCache`, coordinate multi-webhook completion, and resume the job. Add a production timeout reaper for dropped webhooks.

### 8.5 AWS Containerized EC2 Deployment Topology & Shared Solution Structure
- **Why Separate Hosts vs. Co-Located Control Plane**:
  - **Do not** dedicate separate EC2 instances to `User Config App`, `UserConfigService`, `JobFactory`, or individual `Job Service`s—most traffic is low-volume config edits or bursty I/O-bound 30-minute slots, and splitting `UserConfigService` from `JobFactory` risks out-of-sync `Public.Users` / `Public.Jobs` writes.
  - **Do not** dynamically spawn/destroy Docker containers via `docker.sock` per job; instead run **1–N warm, identical stateless `Job Service` worker containers** using Hangfire async worker concurrency.
- **Target AWS EC2 Layout**:
  1. **EC2 #1 (Dedicated PostgreSQL Host)**: Runs the PostgreSQL container on a persistent EBS mount with automated off-box `pg_dump` backups to **Amazon S3**, explicit `max_connections` budgeting, and isolation from worker CPU/RAM spikes.
  2. **EC2 #2 (App / Web Host — or Web EC2 + Pipeline EC2 if strict network separation is desired)**:
     - **Nginx Reverse Proxy Container**: Public web ingress (`/`, `/api/*`), TLS termination, SPA fallback.
     - **FE Container**: Static built Vue 3 + Vuetify 3 bundle.
     - **BE Web Container (`UserConfigService` + `JobFactory`)**: Co-located in one `.NET` host for atomic Postgres transactions across `Public.Users` and `Public.Jobs` (`ASP.NET Core Identity` + Postgres Data Protection keys).
     - **Isolated Pipeline Control-Plane Container**: `Scheduler`, Hangfire Dashboard/Server (`Start Jobs`, `Release Job(s) by ID`, `Cache Clearer`), `Cache Control .NET`, `EmailQueue .NET` + `Release Gate` → singleton `IAmazonSimpleEmailServiceV2`, and authenticated `/api/webhooks/apify` (not routed behind user-facing Nginx `/` / `/api/*` web paths).
     - **`1..N` Warm `Job Service` Worker Containers**: Stateless replicas (`DataBuilder` + `DataService` + `MimeDigestBuilder`) consuming Hangfire queues and writing MIME payloads to `public.emailQueue` without AWS SES credentials.
- **Shared `.NET` Solution Organization**:
  - Keep `StockEmailSystem.Domain`, `StockEmailSystem.Infrastructure`, `StockEmailSystem.DataService`, `StockEmailSystem.DataBuilder`, and `StockEmailSystem.EmailFactory` (with `MimeDigestBuilder` decoupled from `SesV2EmailDeliveryClient`) as shared class libraries in [StockEmailSystem.slnx](./StockEmailSystem.slnx), exposing thin separate host projects (`WebApi`, `ControlPlane`, `JobWorker`) as needed for containerization.
