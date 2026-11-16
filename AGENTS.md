# StockEmailSystem — Agent Memory & Workspace Instructions

## Project Overview
**StockEmailSystem** is a modular monolith **.NET** application (currently built on `net10.0` in [Directory.Build.props](./Directory.Build.props); long-term `net11.0` target noted in [Standards.md](./Standards.md)) that orchestrates user-scheduled, customizable stock market, sentiment, and market-intelligence digest emails.

Under the **V2 architecture** ([diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio)), external integrations implement a hard-typed **`IDataSourceClient`** contract (`EndpointURL`, JSON data response, `appsettings`-injected payload-reading `LLM Summary Prompt`, and `UsesWebhook` flag). **`DataService`** consolidates fetching (`DataRequestSystem`), LLM summarization (`NLPService`), and caching into **`IDataSourceCache`** (kept in-memory for now; Redis is future work before production).

PostgreSQL stores user profiles, recurring daily **ET (`America/New_York`)** 30-minute jobs, service capability flags, data sources, and per-job/per-service source selections across six tables: `users`, `services`, `datasources`, `users_jobs`, `user_selected_services`, and `user_selected_sources`. Requests are routed only to their selected legal data sources before **`DataBuilder`** and **`EmailFactory` (MimeKit)** assemble modular email blocks and deliver via **Amazon SES**.

Refer to [architecture.md](./architecture.md) and [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio) for the authoritative V2 system design, module responsibilities, and setup instructions (superseding V1 [diagrams/SystemArchitecture.xml](./diagrams/SystemArchitecture.xml)).

---

## Core Technology Stack
- **Runtime & SDK**: .NET 10 (`net10.0` in `Directory.Build.props`; keep `net10.0` for V2 implementation; `net11.0` target in [Standards.md](./Standards.md))
- **Solution Format**: Modular Monolith (`StockEmailSystem.slnx`) managed via `Directory.Build.props` and Central Package Management (`Directory.Packages.props`)
- **Scheduling**: **Hangfire** (`Hangfire.PostgreSql`, `Hangfire.AspNetCore`) backed by **PostgreSQL**:
  - Recurring Hangfire dispatcher fires every 30 minutes (`America/New_York` / ET, 24-hour format `:00` and `:30` slots) scanning `users_jobs` for matching `triggerTimeStamp`s.
  - Exposes manual **Run Now** triggers for each 30-minute ET slot (`00:00`–`23:30`) for testing (e.g., `08:00` ET).
- **Caching & Coordination (`IDataSourceCache`)**: In-memory cache for now (Redis via `StackExchange.Redis` is future pre-production work) storing:
  - Raw per-source JSON/normalized payloads keyed per `(dataSource, service, date + 30-min ET timeSlot)`
  - Combination LLM reports keyed per `(service, canonical sorted [sources], date + 30-min ET timeSlot)` (+ prompt hash)
  - In-flight deduplication state
- **External Integrations (Hard-Typed `IDataSourceClient` Implementations + LLM API)**:
  - **Databento** (`DatabentoClient`): Stock price ingestion (`ohlcv-1d`)
  - **ApifySentiment** (`ApifyClient`): Sentiment scraping (`UsesWebhook = true`) via **WebHook** or local polling fallback
  - **ArbitraryDataClient** (Mock source for V2 testing): Returns JSON wrapping `"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source"` and flows through the pipeline like a standard data source
  - **LLM API** (**DeepSeek**): Full-context synthesis inside `DataService.NLPService` combining the master financial analyst prompt with only the selected sources' `appsettings`-injected payload-reading prompts
- **Email Construction & Delivery**: **MimeKit** (`EmailFactory`, modular email blocks; dedicated library is future work) + **Amazon SES** (`AWSSDK.SimpleEmailV2`) + local `.eml` output writer
- **Data Access**: Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`)
- **Logging & API**: Serilog, ASP.NET Core OpenAPI + Swagger UI
- **Testing**: xUnit, FluentAssertions, NSubstitute

---

## Architectural Guardrails (Modular Monolith)
All code resides under `src/` and `tests/` following the component boundaries in [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio):

1. **`StockEmailSystem.Domain`**:
   - Zero external package dependencies.
   - Shared Entities (`User`, `ServiceCatalogItem`, `DataSourceInfo`, `UserJob`, `UserSelectedService`, `UserSelectedSource`), Value Objects (`TickerSymbol`, `ServiceName`, `TriggerTimeSlot`), `IDataSourceClient` contracts/models, `IDataSourceCache` abstraction, and `Result<T>`.
2. **`StockEmailSystem.Scheduler`**:
   - Triggered by **Hangfire** every 30 minutes (ET) or via manual **Run Now** slot triggers.
   - Reads matching `users_jobs`, `user_selected_services`, and `user_selected_sources` from PostgreSQL: checks **`Data Source Cache`** first (**`1st` path** -> `DataBuilder`) and dispatches missing work (**`2nd` path** -> `DataService`).
3. **`StockEmailSystem.DataService`** *(V2 consolidated module: Fetching + Summarization + Caching)*:
   - **`DataRequestSystem`**: Matches each request's selected `user_selected_sources` to hard-typed `IDataSourceClient` implementations (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient`).
   - **`NLPService`** *(folded directly into `DataService`)*: Owns the master financial analyst system prompt and appends only the selected sources' `appsettings`-injected payload-reading `LLM Summary Prompt`s when calling the **LLM API**.
   - **`Orchestrator`**: Coordinates `DataRequestSystem`, async WebHook callbacks (`UsesWebhook`), `NLPService`, writes both raw per-source payloads and combination-keyed LLM reports into **`Data Source Cache`** (**`2nd` path**), and keeps the completion signal to **`DataBuilder`** alive.
4. **`StockEmailSystem.DataBuilder`**:
   - Reads resolved combination reports/data from **`Data Source Cache`** (immediate **`1st` path** cache hits and newly cached **`2nd` path** items signaled by `DataService`) and aggregates all selected services/sources into modular digest blocks.
5. **`StockEmailSystem.EmailFactory`**:
   - Builds multipart HTML/Plain-Text `MimeMessage` instances from modular blocks using **.NET MimeKit** and dispatches via **Amazon SES** (or writes `.eml` files locally).
6. **`StockEmailSystem.Infrastructure`**, **`StockEmailSystem.DBAccessor`**, & **`StockEmailSystem.Api`**:
   - `Infrastructure`: PostgreSQL EF Core `StockEmailDbContext` (`users`, `services`, `datasources`, `users_jobs`, `user_selected_services`, `user_selected_sources`), repositories, and in-memory `IDataSourceCache`.
   - `DBAccessor`: Exposes CRUD/validation endpoints for `users`, `users_jobs`, `user_selected_services`, and `user_selected_sources` (plus read-only `datasources` if needed). **Do NOT expose `services` endpoints**—adding services uses a specialized internal/migration process.
   - `Api`: Hosts Hangfire Server & Dashboard (`/hangfire`), manual Run-Now slot endpoints, Apify WebHook endpoints (`/api/webhooks/apify`), `DBAccessor`, `DataBuilder` inspection endpoints, and Swagger UI (`/swagger`).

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
  - Prefer `Result<T>` for expected domain/validation errors (including rejecting illegal `user_selected_sources` against `services.accepts*` flags).
  - Ensure WebHook handlers (`UsesWebhook = true`) and Amazon SES dispatchers are **idempotent**.
- **Package Management**:
  - Pin all NuGet package versions centrally in `Directory.Packages.props`.

---

## Common Commands
```powershell
# Restore & build solution
dotnet restore
dotnet build --configuration Debug

# Run unit tests
dotnet test tests/StockEmailSystem.UnitTests

# Run all tests
dotnet test

# Create & apply EF Core migrations
dotnet ef migrations add <MigrationName> --project src/StockEmailSystem.Infrastructure --startup-project src/StockEmailSystem.Api
dotnet ef database update --project src/StockEmailSystem.Infrastructure --startup-project src/StockEmailSystem.Api
```

---

## Agent Memory Workflow
When making significant architectural or structural changes:
1. Check [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio) and update [architecture.md](./architecture.md) if modules, data flows, or setup requirements change.
2. Keep `AGENTS.md` and `Agent.md` synchronized with active build/test commands, domain invariants, and module boundaries.
3. Place domain-specific or subsystem-specific rules in `.agents/rules/*.md`.
