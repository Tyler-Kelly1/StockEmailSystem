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
