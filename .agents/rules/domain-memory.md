# Domain Memory — StockEmailSystem Components, Contracts & Invariants (V2)

## 1. Core System Modules ([diagrams/StockMailSystemV2.drawio](../../diagrams/StockMailSystemV2.drawio))

1. **PostgreSQL Data Model (UUIDs & 6 Tables)**:
   - **`users`**: `uuid` (`Guid` PK), `username`, `email`.
   - **`services`**: `service` (PK), `acceptsDatabento`, `acceptsApifySentiment`, `acceptsArbitraryDataClient`.
     - **Internal only**: Do NOT expose `services` CRUD endpoints via `DBAccessor`. Adding services requires a future specialized process.
     - **Naming Convention**: `<TARGET>_<KIND>` uppercase snake case (e.g., `NVDA_TICKER`, `MSFT_TICKER`, `MARKET_EARNINGS`, `TEST_MOCK`). Never combine a service and source in a service name (use `NVDA_TICKER` + an earnings source, never `NVDA_EARNINGS`).
     - **Initial Test Seed**: Seed only `NVDA_TICKER`, `MSFT_TICKER`, and `TEST_MOCK`.
   - **`datasources`**: `dataSource` (PK), `costPerRequest` (`decimal?`, left null/blank for now; internal-only spending calculation field).
   - **`users_jobs`**: `uuid` (FK), `jobId` (`Guid` PK), `triggerTimeStamp` (recurring daily 24-hour time-of-day in **`America/New_York` (ET)** restricted to 30-minute increments `:00` and `:30`, e.g., `08:00`). Supports multiple jobs per user.
   - **`user_selected_services`**: `uuid`, `jobId`, `service`.
   - **`user_selected_sources`**: `uuid`, `jobId`, `service`, `dataSource`. Must validate that the chosen `dataSource` is legal for `service` per `services.accepts*`.

2. **`Scheduler` & `HangFire Scheduler`**:
   - Recurring Hangfire dispatcher runs **every 30 minutes (ET)**, scanning `users_jobs` for matching `triggerTimeStamp`s (`00:00`–`23:30`).
   - Also provides a manual **Run Now** trigger per 30-minute ET slot (`00:00`–`23:30`) for testing (e.g., testing `08:00`).
   - Evaluates each `(service, [sources], date + 30-min ET slot)` against **`IDataSourceCache`**:
     - **Path `1st` (Cache Hit)**: Combination LLM report is cached; routed directly to **`DataBuilder`**.
     - **Path `2nd` (Cache Miss)**: Dispatched to **`DataService`**.

3. **`DataService` (`DataRequestSystem` + `Orchestrator` + folded `NLPService`)**:
   - Owns **fetching, LLM summarizing, and caching** as one module (`StockEmailSystem.NLPService` folds directly into `StockEmailSystem.DataService`).
   - **Hard-Typed `IDataSourceClient` Contract**:
     - Added only by admins/developers (server restart required for new sources).
     - Properties/Contract: `EndpointURL`, `JSON data response`, `LLM Summary Prompt` (injected via `appsettings.test.json` / `appsettings.production.json`; explains **only how to read the incoming source JSON payload**), `UsesWebhook`.
     - **DatabentoClient (`Databento`, `UsesWebhook = false`)**: Queries `DBEQ.BASIC` (or `EQUS.MINI`) `ohlcv-1d` bars using `decimal` precision.
     - **ApifyClient (`ApifySentiment`, `UsesWebhook = true`)**: Defined in [SnetimentSchema.txt](../../API%20Schemas/SnetimentSchema.txt) and [SentimentDatasetItemSample.json](../../API%20Schemas/SentimentDatasetItemSample.json); uses `benthepythondev~stock-sentiment-intelligence` via async WebHook or local polling fallback.
     - **ArbitraryDataClient (Mock source, `UsesWebhook = false`)**: Returns a JSON object wrapping `"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source"` and runs through normal LLM summarization and caching.
   - **`NLPService` (`LLM API` <-> `Orchestrator`)**:
     - Retains a **Master Financial Analyst Prompt** explaining its analyst role and modular JSON output schema (generalized where applicable across single-source, multi-source, mock, and non-ticker services).
     - Appends **only** the selected sources' `appsettings`-injected payload-reading prompts afterward alongside the raw JSON payloads when calling **DeepSeek**.
   - **`Orchestrator`**:
     - Reuses cached raw per-source payloads when present in the same ET slot, fetches missing sources via `DataRequestSystem`, writes both raw payloads and combination LLM reports to **`IDataSourceCache`** (**Path `2nd`**), and keeps the completion signal (`CorrelationId`) to **`DataBuilder`** alive.

4. **`Data Source Cache` (`IDataSourceCache` — In-Memory for Now)**:
   - Redis is deferred to pre-production; keep in-memory cache now.
   - **Raw Source Layer**: Keyed per `(dataSource, service, date + 30-min ET timeSlot)`.
   - **Combination LLM Report Layer**: Keyed per `(service, canonical sorted [sources], date + 30-min ET timeSlot)` (+ prompt hash).

5. **`DataBuilder` & `EmailFactory` (`.NET MimeKit` -> `Amazon SES`)**:
   - `DataBuilder` reads resolved reports from `IDataSourceCache` (Path `1st` hits + Path `2nd` signaled completions) and builds modular digest blocks.
   - `EmailFactory` renders modular HTML + Plain-Text `MimeMessage` blocks via **MimeKit** and delivers through **Amazon SES** (and/or local `.eml` output). A better-fit dedicated email rendering library is future work.

---

## 2. Critical Domain Invariants
- **Linguistically Correct Spelling**: Always use standard spelling in code, schema, and docs (`ApifySentiment`, `ArbitraryDataClient`, `PostgreSQL`, `Databento`).
- **Financial & Cost Precision**: All Databento prices, percentage changes, and `datasources.costPerRequest` must use `decimal`. Never use `float` or `double`.
- **ET 30-Minute Time Slots**: `users_jobs.triggerTimeStamp` and cache time buckets allow only 24-hour ET (`America/New_York`) `:00` and `:30` increments (`00:00`–`23:30`). Store runtime timestamps in UTC (`DateTimeOffset`).
- **Dependency Injection & Configuration ([Standards.md](../../Standards.md))**: Share state/services via DI interfaces; inject connection strings, API keys, `EndpointURL`s, `UsesWebhook`, and payload-reading `LLM Summary Prompt`s via `appsettings.test.json` and `appsettings.production.json`.
- **Legal Source Routing**: Never query or summarize a `dataSource` not selected in `user_selected_sources`, and validate selections against `services.accepts*`.
- **Cache Stampede Prevention & Idempotency**: Deduplicate concurrent in-flight source fetches and combination LLM runs per slot; keep WebHook callbacks (`UsesWebhook = true`) and SES delivery strictly idempotent.
