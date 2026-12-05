# Agent Memory Index (`Agent.md`)

This file serves as the persistent memory hub and operational playbook for AI agents working in the **StockEmailSystem** repository.

> **Note on Auto-Discovery**: Antigravity and compatible agents automatically load [AGENTS.md](./AGENTS.md) and scoped rules in `.agents/rules/`. Keep this file and `AGENTS.md` aligned when updating project-wide memory.

---

## 1. Memory & Architecture Map

| File | Purpose | Scope |
| :--- | :--- | :--- |
| [AGENTS.md](./AGENTS.md) | Primary auto-loaded workspace instructions, build commands, and V3 distributed multi-host guardrails | Root / Always-On |
| [Standards.md](./Standards.md) | Core DI-first, `appsettings.test.json` / `appsettings.production.json`, and long-term .NET 11 standards | Root / Core Standards |
| [architecture.md](./architecture.md) | System architecture (V3 implemented in §8 + V2 baseline), DB schema, `PG LOCK GATE`, `email_queue`, and setup guide | Root / Reference |
| [frontend_architecture.md](./frontend_architecture.md) | Vue 3 + Vuetify 3 + TypeScript SPA, Nginx topology, Cookie/CSRF auth, `APIResponse<T>`, Pinia & styling architecture | Root / Frontend Reference |
| [theme.md](./theme.md) | Material 3 Mauve/Rose color scheme, Figma baseline token mapping, CSS variables, and WCAG contrast audit | Root / Design Tokens |
| [FurtureWork.md](./FurtureWork.md) | Post-V3 roadmap & completed V3 scalability checklist | Root / Roadmap |
| [diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio) | Authoritative V3 distributed architecture diagram (Web Tier, Control-Plane, Job Service workers, Postgres cache & emailQueue) | Diagram / Source of Truth |
| [diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio) | Historical V2 Draw.io system architecture diagram (superseded by `StockMailSystemV3.drawio`) | Diagram / Legacy V2 |
| [diagrams/SystemArchitecture.xml](./diagrams/SystemArchitecture.xml) | Legacy V1 Draw.io diagram (superseded by `StockMailSystemV2.drawio`) | Diagram / Legacy |
| [UI_Mocks/FEWebAppFlow.drawio](./UI_Mocks/FEWebAppFlow.drawio) | Frontend web app screen & panel navigation flow (`Welcome`, `Login`/`Sign up`, `Dashboard`, `Configure Daily Digest`) | UI Mock / Flow |
| [UI_Mocks/UpdateServices.png](./UI_Mocks/UpdateServices.png) | High-res visual mock for `Select Services` (autocomplete + chips) and frosted `Email Preview` (`UpdateServices.fig` source) | UI Mock / Visual |
| [.agents/rules/dotnet-standards.md](./.agents/rules/dotnet-standards.md) | Detailed C#, EF Core, Hangfire, DI, cache key conventions, resilience, and testing standards | Workspace Rule |
| [.agents/rules/domain-memory.md](./.agents/rules/domain-memory.md) | Core V3 domain invariants for `WebApi`, `ControlPlane`, `JobWorker`, `DataService`, `IDistributedDataCache`, `EmailDelivery`, and DB | Workspace Rule |

---

## 2. Project Context & Current State
- **Project Name**: `StockEmailSystem`
- **Primary Ecosystem**: .NET 10 Distributed Multi-Host Platform (`StockEmailSystem.slnx`, `net10.0`; `net11.0` long-term target in [Standards.md](./Standards.md)) + Vue 3 / Vuetify 3 / TypeScript SPA (`frontend/`)
- **Current Phase**: **V3 Architecture & Web App Implemented** ([diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio), [architecture.md](./architecture.md) §8, [frontend_architecture.md](./frontend_architecture.md), [theme.md](./theme.md)):
  - Squashed PostgreSQL baseline (`InitialV3Schema`), ASP.NET Core Identity + Data Protection keys, normalized `service_allowed_sources`, web-only `public_services`/`public_datasources`, `UNLOGGED` two-layer caches (`raw_data_cache`, `data_combination_cache`) with non-blocking `PG LOCK GATE`, durable webhook runs/waiters, durable `email_queue` (`UQ_email_queue_job_slot`).
  - Three focused `.NET` hosts (`WebApi`, `ControlPlane`, `JobWorker`) + `frontend/` SPA + multi-stage Dockerfiles, isolated Nginx (`nginx.conf` + `webhook-ingress.conf`), `docker-compose.v3.yml`, and AWS EC2 templates (`deploy/ec2/`).
  - Legacy V2 `StockEmailSystem.Api`, `StockEmailSystem.DBAccessor`, `InMemoryDataSourceCache`, `ApifyInFlightRunStore`, and `DigestExecutionStore` retired.
- **Historical V2 Prototype Reference ([diagrams/StockMailSystemV2.drawio](./diagrams/StockMailSystemV2.drawio))**:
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
   - Respect V3 host and module boundaries (`WebApi`/`UserConfig`, `ControlPlane`/`Scheduler`/`EmailDelivery`, `JobWorker`/`DataBuilder`/`DataService`/`EmailFactory`, `Infrastructure`, `Domain`, `frontend/`).
2. **Service & Source Rules**:
   - **Do NOT expose internal `services` CRUD in `WebApi`**: Public UI reads only `public_services` / `public_datasources` and compatibility maps. Adding internal services uses migrations/admin workflows.
   - **Naming Convention**: Services follow `<TARGET>_<KIND>` (`NVDA_TICKER`, `MSFT_TICKER`, `MARKET_EARNINGS`, `TEST_MOCK`)—never encode data sources into service names (e.g., use `NVDA_TICKER` + earnings source, not `NVDA_EARNINGS`).
   - **Initial Test Seed**: Seed `NVDA_TICKER`, `MSFT_TICKER`, and `TEST_MOCK` in `services` (with `service_allowed_sources` and `public_services` / `public_datasources`), with default `08:00` ET job for testing. Leave `datasources.costPerRequest` null/blank for now.
   - **Validation**: Enforce legal source checks in `user_selected_sources` against `service_allowed_sources` and disallow newly adding retired (`public_services.is_active = false`) services while permitting keeping/removing already-selected ones.
   - **Spelling**: Always use linguistically correct spelling (`ApifySentiment`, `ArbitraryDataClient`, `PostgreSQL`, `Databento`).
3. **Cache-Intensive Design & Financial Data Accuracy**:
   - Key raw payloads per `(dataSource, service, date + 30-min ET slot)` and LLM reports per `(service, canonical sorted [sources], date + 30-min ET slot, promptVersionHash)` in PostgreSQL `UNLOGGED` caches (`raw_data_cache`, `data_combination_cache`) via `IDistributedDataCache`.
   - Protect against cache stampedes via non-blocking atomic **`PG LOCK GATE`** leases (`PENDING | READY | FAILED` with `locked_until` — never hold open DB transactions across external HTTP/LLM calls).
   - Use `decimal` for prices, percentages, and `costPerRequest`. Never use `float` or `double`.
   - Use `America/New_York` (ET) 24-hour 30-minute increments (`:00`, `:30`) for job trigger times; store runtime timestamps in UTC (`DateTimeOffset`).
   - Ensure WebHook correlation (`UsesWebhook = true`), `email_queue` (`UQ_email_queue_job_slot`), and SES delivery (`ControlPlane` only) are strictly idempotent.
4. **Testing Discipline**:
   - Every backend module requires unit tests in `tests/StockEmailSystem.UnitTests` and PostgreSQL persistence/API flows require real-Postgres Testcontainers tests in `tests/StockEmailSystem.IntegrationTests`.
   - Frontend changes require `npm run type-check`, `npm run test:unit` (Vitest), and `npm run build`.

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
- **ADR-010 (Frontend SPA Stack, Nginx Same-Origin Isolation & Web Catalog)**: Build the frontend as a stateless **Vue 3 + Vuetify 3 + TypeScript + Pinia (in-memory only)** SPA in a dedicated FE container behind **Nginx** on the same server as a **BE Web Container (`UserConfigService` + `JobFactory`)**. All BE web routes live under `/api/*`, with no cross-origin prod consumers, leaving the Main System Service (Hangfire, webhooks, `DataService`, `EmailFactory`) isolated with PostgreSQL as the sole shared boundary. Separate web-only public catalog tables (FK-linked to internal `services` with `isActive`, and `datasources`) + compatibility map support batch `Confirm` digest saves and real-time dummy-text `Email Preview`.
- **ADR-011 (ASP.NET Core Identity Sliding Cookies, Dual CSRF & Boot Hydration)**: Use `HttpOnly` sliding-expiration cookies with Postgres-persisted Data Protection keys (`CookieSecurePolicy.SameAsRequest` in Dev, `Always` in Prod), dual CSRF protection (`X-CSRF: 1` / `X-Requested-With` + `IAntiforgery` `XSRF-TOKEN` rotated on login/register/logout with `GET /api/auth/csrf` fallback), and a `GET /api/auth/me` boot gate routing `500`/network errors to `/500` (with Retry) rather than `/login`.
- **ADR-012 (Consumer-Independent Service Layer `APIResponse<T>` & Styling Hierarchy)**: Services catch all errors and return discriminated-union `APIResponse<T>` (`{ success: true; data: T }` / `{ success: true }` for `void` vs. `{ success: false; errorMessage: string; type: number }` with `type: 0` for network failures), leaving `401`/`500` routing and overrides to parent consumers. Vuetify `ThemeDefinition` owns runtime colors ([theme.md](./theme.md)), while global SCSS (`settings.scss` + `main.scss` imported after Vuetify) owns shared component modifiers and takes precedence on conflicts.
- **ADR-013 (V3 PostgreSQL Distributed Cache, `PG LOCK GATE` & `Cache Control .NET`)**: Supersede V2's in-memory cache and earlier Redis deferral with two PostgreSQL cache tables (`Public.rawDataCache` owned by `DataService`, `public.dataCombination` owned by `DataBuilder`, recommended `UNLOGGED`), guarded by non-blocking atomic row-lease `PG LOCK GATE` states (`PENDING | FAILED | READY` with `locked_until` and short `FAILED` cooldowns—never open DB transactions across external HTTP/LLM/webhook calls) and a recurring Hangfire `Cache Clearer` driving `Cache Control .NET` batched TTL/MIME cleanup.
- **ADR-014 (V3 `1 Job = 1 Email` Workers, `EmailFactory` Split & `public.emailQueue` + `Release Gate`)**: Fan out `Scheduler` per `UserJob` into warm stateless `Job Service` worker containers (`DataBuilder` + `DataService` + `MimeDigestBuilder`) that render complete MIME payloads directly into durable `public.emailQueue` (`QUEUED | RELEASE_REQUESTED | SENT | FAILED`, unique on `(job_id, et_date, time_slot)`). Keep stateful Amazon SES dispatch (`EmailQueue .NET` + `Release Gate` triggered by `Public.Jobs` `Job Release Time` → `"Release Job(s) by ID"`) in the isolated pipeline control plane for centralized rate-limiting (`MaxSendRate`) and least-privilege AWS credentials.
- **ADR-015 (V3 AWS Containerized EC2 Topology & Co-Located Control/Web Boundaries)**: Deploy PostgreSQL on a dedicated DB EC2/volume (with S3 `pg_dump` backups), keep `UserConfigService` + `JobFactory` together in one `.NET` BE Web container behind Nginx alongside the static Vue FE container (avoiding separate EC2s per web module and preserving atomic Postgres transactions across `Public.Users` and `Public.Jobs`), isolate the Pipeline Control-Plane (`Scheduler`, `Cache Control`, `EmailQueue`/`Release Gate`, authenticated webhook receiver) from public web Nginx ingress, and scale `1..N` generic warm `Job Service` worker containers via Hangfire async concurrency (never dynamic `docker.sock` container spawning).
