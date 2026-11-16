# Agent Memory Index (`Agent.md`)

This file serves as the persistent memory hub and operational playbook for AI agents working in the **StockEmailSystem** repository.

> **Note on Auto-Discovery**: Antigravity and compatible agents automatically load [AGENTS.md](./AGENTS.md) and scoped rules in `.agents/rules/`. Keep this file and `AGENTS.md` aligned when updating project-wide memory.

---

## 1. Memory & Architecture Map

| File | Purpose | Scope |
| :--- | :--- | :--- |
| [AGENTS.md](./AGENTS.md) | Primary auto-loaded workspace instructions, build commands, and V2 Modular Monolith guardrails | Root / Always-On |
| [Standards.md](./Standards.md) | Core DI-first, `appsettings.test.json` / `appsettings.production.json`, and long-term .NET 11 standards | Root / Core Standards |
| [architecture.md](./architecture.md) | V2 system architecture, 6-table DB schema, `1st`/`2nd` path flows, `IDataSourceClient`, and setup guide | Root / Reference |
| [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio) | Authoritative V2 Draw.io system architecture diagram (supersedes `SystemArchitecture.xml`) | Diagram / Source of Truth |
| [diagrams/SystemArchitecture.xml](./diagrams/SystemArchitecture.xml) | Legacy V1 Draw.io diagram (superseded by `StockMailSystemV2.drawio`) | Diagram / Legacy |
| [.agents/rules/dotnet-standards.md](./.agents/rules/dotnet-standards.md) | Detailed C#, EF Core, Hangfire, DI, cache key conventions, resilience, and testing standards | Workspace Rule |
| [.agents/rules/domain-memory.md](./.agents/rules/domain-memory.md) | Core V2 domain invariants for `Scheduler`, `DataService`, `IDataSourceClient`, `IDataSourceCache`, `DB`, `DataBuilder`, and `EmailFactory` | Workspace Rule |

---

## 2. Project Context & Current State
- **Project Name**: `StockEmailSystem`
- **Primary Ecosystem**: .NET Modular Monolith (**keep `net10.0`** in `Directory.Build.props` for V2 build; `net11.0` remains target in [Standards.md](./Standards.md))
- **Current Phase**: V2 Architecture Implemented (`net10.0`, 6-table PostgreSQL UUID schema, consolidated `DataService`, in-memory `IDataSourceCache`, modular `EmailFactory` blocks)
- **Authoritative V2 Pipeline ([diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio))**:
  1. **Scheduling (`Postgres DB` -> `HangFire Scheduler` -> `Scheduler`)**:
     - PostgreSQL holds `users` (UUID PK), `services` (internal catalog), `datasources` (`dataSource`, `costPerRequest`), `users_jobs` (`uuid`, `jobId`, recurring daily 24h ET 30-min `triggerTimeStamp`), `user_selected_services`, and `user_selected_sources`.
     - Hangfire dispatcher fires every **30 minutes (`America/New_York` / ET)** to run all matching `users_jobs` for that `:00` or `:30` slot, plus manual **Run Now** slot triggers for all 48 half-hour slots (`00:00`–`23:30`).
     - **Path `1st` (Cache Hit)**: `(service, [sources], date+slot)` LLM report is already cached in `IDataSourceCache`; routed directly to **`DataBuilder`**.
     - **Path `2nd` (Cache Miss)**: Missing raw data and/or combination report; routed to **`DataService`**.
  2. **Unified `DataService` (`DataRequestSystem` + `Orchestrator` + `NLPService`)**:
     - `StockEmailSystem.NLPService` folds directly into `StockEmailSystem.DataService`.
     - **`DataRequestSystem`** matches each request's selected legal `IDataSourceClient`s (`DatabentoClient`, `ApifyClient`, and mock `ArbitraryDataClient`)—hard-typed classes added by admins/developers requiring server restart on new source additions.
     - **`NLPService`** keeps its own **Master Financial Analyst Prompt** and injects only the selected sources' `appsettings`-configured payload-reading `LLM Summary Prompt`s afterward when calling **`LLM API`** (DeepSeek).
     - **`Orchestrator`** writes raw per-source payloads (`(dataSource, service, date+slot)`) and combination LLM reports (`(service, sorted [sources], date+slot)`) into in-memory **`IDataSourceCache`** (`2nd` path), keeping the completion signal to **`DataBuilder`** alive.
  3. **Aggregation & Dispatch (`Data Source Cache` -> `DataBuilder` -> `EmailFactory (.NET MimeKit)` -> `Amazon SES`)**: **`DataBuilder`** reads resolved reports from `IDataSourceCache` and **`EmailFactory`** renders modular email blocks for delivery via **Amazon SES** (or `.eml` locally).

---

## 3. Agent Operating Principles
1. **Verify Before Modifying**:
   - Check `Directory.Packages.props` and `Directory.Build.props` before adding NuGet packages or changing compiler flags.
   - Respect V2 module boundaries (`Scheduler`, consolidated `DataService`, `DataBuilder`, `EmailFactory`, `Infrastructure`, `DBAccessor`).
2. **Service & Source Rules**:
   - **Do NOT expose `services` in `DBAccessor`**: Adding new services will use a future specialized admin/migration process.
   - **Naming Convention**: Services follow `<TARGET>_<KIND>` (`NVDA_TICKER`, `MSFT_TICKER`, `MARKET_EARNINGS`, `TEST_MOCK`)—never encode data sources into service names (e.g., use `NVDA_TICKER` + earnings source, not `NVDA_EARNINGS`).
   - **Initial Test Seed**: Seed only `NVDA_TICKER`, `MSFT_TICKER`, and `TEST_MOCK` in `services`, with default `08:00` ET job for testing. Leave `datasources.costPerRequest` null/blank for now.
   - **Validation**: Enforce legal source checks in `user_selected_sources` against `services.accepts*` flags.
   - **Spelling**: Always use linguistically correct spelling (`ApifySentiment`, `ArbitraryDataClient`, `PostgreSQL`, `Databento`).
3. **Cache-Intensive Design & Financial Data Accuracy**:
   - Key raw payloads per `(dataSource, service, date + 30-min ET slot)` and LLM reports per `(service, canonical sorted [sources], date + 30-min ET slot)` (+ prompt hash) in in-memory `IDataSourceCache`.
   - Protect against cache stampedes by deduplicating concurrent in-flight fetches and LLM synthesis.
   - Use `decimal` for prices, percentages, and `costPerRequest`. Never use `float` or `double`.
   - Use `America/New_York` (ET) 24-hour 30-minute increments (`:00`, `:30`) for job trigger times; store runtime timestamps in UTC (`DateTimeOffset`).
   - Ensure WebHook correlation (`UsesWebhook = true`) and Amazon SES dispatch are strictly idempotent.
4. **Testing Discipline**:
   - Every module requires unit tests in `tests/StockEmailSystem.UnitTests`.

---

## 4. Decision Log (ADR Summary)
- **ADR-001 (Deployment Topology)**: Modular Monolith in a single `.NET` solution (`net10.0` kept for V2 refactor), with `StockEmailSystem.Api` hosting endpoints and Hangfire Server.
- **ADR-002 (Async WebHook Correlation)**: For `IDataSourceClient` implementations with `UsesWebhook = true` (e.g., `ApifyClient`), `DataService` triggers external runs and awaits WebHook callbacks (or local polling fallback) before continuing to `NLPService` and keeping the `DataBuilder` completion signal alive.
- **ADR-003 (Modular Block Digest Assembly)**: `DataBuilder` aggregates `1st`-path cache hits and `2nd`-path cache completions into modular email blocks rendered by `EmailFactory` (MimeKit) and sent via Amazon SES (dedicated rendering library is future work).
- **ADR-004 (In-Memory `IDataSourceCache` Now, Redis Later)**: Keep `IDataSourceCache` in-memory during V2 refactor with strict time-slot and canonical combination keys; swap in Redis (`StackExchange.Redis`) before production.
- **ADR-005 (V2 Consolidation of `NLPService` into `DataService`)**: Fold `StockEmailSystem.NLPService` directly into `StockEmailSystem.DataService` alongside `DataRequestSystem` and `Orchestrator`.
- **ADR-006 (Hard-Typed `IDataSourceClient` + Layered Prompting)**: Sources are hard-typed C# classes (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient` mock returning JSON wrapping `"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source"`). `NLPService` holds a master financial-analyst prompt (with modular JSON schema generalized where applicable) and injects only enabled sources' `appsettings`-configured payload-reading prompts afterward.
- **ADR-007 (Time-Slotted Raw + Combination Caching)**: Key raw data per `(dataSource, service, date + 30-min ET slot)` and LLM reports per `(service, canonical sorted [sources], date + 30-min ET slot)` (+ prompt hash), supporting only `:00` and `:30` 24-hour ET increments.
- **ADR-008 (6-Table PostgreSQL Schema & Internal `services` Catalog)**: Migrate to UUID-based `users`, internal `services`, `datasources` (`costPerRequest` blank for now), `users_jobs` (multiple daily 24h ET jobs per user), `user_selected_services`, and `user_selected_sources` (with legal-source validation; `services` not exposed in `DBAccessor`).
- **ADR-009 (30-Minute ET Hangfire Dispatcher + Run Now Slots)**: Run a recurring Hangfire job every 30 minutes ET to process matching `users_jobs` slots, alongside manual Run-Now triggers for all 48 half-hour slots (`00:00`–`23:30`).
