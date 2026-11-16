# .NET Engineering & Testing Standards

## 1. Solution & Project Configuration
- **Core Standards ([Standards.md](../../Standards.md))**:
  - **Dependency Injection (DI) is King**: Always share functionality or state across modules/components via Dependency Injection using interface abstractions (interface injection).
  - **Environment Configuration (`appsettings.test.json` & `appsettings.production.json`)**: Store and inject database connection sources, API keys, external data source `EndpointURL`s, `UsesWebhook` flags, and per-source payload-reading `LLM Summary Prompt`s via `appsettings.test.json` and `appsettings.production.json` (bound to strongly-typed `IOptions<T>` classes via DI). Both files are git-ignored to prevent leaking secrets.
- **Centralized Build Properties (`Directory.Build.props`)**:
  - `TargetFramework`: Keep `net10.0` for the V2 refactor (`Standards.md` specifies long-term `net11.0`)
  - `ImplicitUsings`: `enable`
  - `Nullable`: `enable`
  - `TreatWarningsAsErrors`: `true`
  - `EnforceCodeStyleInBuild`: `true`
- **Central Package Management (`Directory.Packages.props`)**:
  - `<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>`
  - All `<PackageReference Include="..." />` in `.csproj` files must omit the `Version` attribute.

## 2. Modular Monolith & Background Processing Guidelines (V2)
- **Module Boundaries ([diagrams/StockMailSystemV2.drawio](../../diagrams/StockMailSystemV2.drawio))**:
  - Each core component (`Scheduler`, consolidated `DataService` [folding `NLPService` directly into `DataService` alongside `DataRequestSystem` and `Orchestrator`], `DataBuilder`, `EmailFactory`, `Infrastructure`, `DBAccessor`) lives in its own library project and registers its services via a module extension method (e.g., `AddSchedulerModule()`, `AddDataServiceModule()`, `AddDataBuilderModule()`).
  - Modules communicate via well-defined interfaces/contracts in `StockEmailSystem.Domain` (`IDataSourceClient`, `IDataSourceCache`, and orchestrator interfaces).
  - **Hard-Typed Pluggable `IDataSourceClient`s**: Register all hard-typed `IDataSourceClient` implementations (`DatabentoClient`, `ApifyClient`, `ArbitraryDataClient`) in DI (`IEnumerable<IDataSourceClient>` or keyed source registry) so `DataRequestSystem` routes only to legal sources selected in `user_selected_sources`.
- **Hangfire Jobs (`StockEmailSystem.Scheduler` & `StockEmailSystem.Api`)**:
  - Recurring dispatcher executes every **30 minutes (`America/New_York` / ET)** scanning `users_jobs` for matching `triggerTimeStamp`s (`:00` / `:30` 24-hour ET).
  - Expose manual **Run Now** triggers for each 30-minute ET slot (`00:00`–`23:30`) for testing (seed test slot: `08:00` ET).
  - Keep Hangfire job arguments small and serializable (`Guid CorrelationId`, `string TimeSlot`, never large entity graphs), and make jobs idempotent/re-entrant.
- **API & Webhooks (`StockEmailSystem.Api`, `StockEmailSystem.DBAccessor`, & `StockEmailSystem.DataService`)**:
  - Keep Minimal API endpoints thin.
  - `DBAccessor` exposes CRUD for `users`, `users_jobs`, `user_selected_services`, and `user_selected_sources` (validating legal sources against `services.accepts*` flags). **Do NOT expose `services` endpoints**.
  - Validate webhook callbacks (`POST /api/webhooks/apify`) and ensure idempotent handling for any `IDataSourceClient` where `UsesWebhook == true`.
- **Resilience & HTTP Clients**:
  - Register typed HTTP clients for external `IDataSourceClient`s (`DatabentoClient`, `ApifyClient`) and the **LLM API** (`DeepSeekClient`) via `IHttpClientFactory` with transient retry/resilience handling.
- **Email Construction (`StockEmailSystem.EmailFactory`)**:
  - Construct messages using **MimeKit** (`MimeMessage`, `BodyBuilder`) from modular digest blocks with both `HtmlBody` and `TextBody` populated (dedicated rendering library is future work).
  - Dispatch via **Amazon SES** (`IAmazonSimpleEmailServiceV2`) and/or local `.eml` writer in test mode.

## 3. Data Access & Caching (PostgreSQL & In-Memory `IDataSourceCache`)
- **PostgreSQL (EF Core)**:
  - Keep `Domain` entities free of EF Core attributes; use `IEntityTypeConfiguration<T>` in `Infrastructure/Persistence/Configurations/`.
  - Schema tables: `users` (`Guid uuid` PK), `services` (`service` PK, seeded with `NVDA_TICKER`, `MSFT_TICKER`, `TEST_MOCK`), `datasources` (`dataSource` PK, `decimal? costPerRequest` null for now), `users_jobs` (`Guid jobId` PK, `Guid uuid` FK, 24h ET 30-min `triggerTimeStamp`), `user_selected_services`, and `user_selected_sources`.
  - Use `.AsNoTracking()` on read-only schedule and selection queries.
  - Explicitly configure `decimal` precision (`HasPrecision(18, 6)`).
- **In-Memory `IDataSourceCache` (Redis Deferred to Pre-Production)**:
  - Use deterministic, canonical key formatting across both cache layers:
    - **Raw source data**: `datasource:raw:{DATA_SOURCE}:{SERVICE}:{ET_DATE}T{ET_SLOT}`
    - **Combination LLM report**: `datasource:report:{SERVICE}:{CANONICAL_SORTED_SOURCES}:{ET_DATE}T{ET_SLOT}:{PROMPT_HASH}`
    - **In-flight deduplication locks**: `datasource:inflight:{SCOPE_KEY}`
  - Serialize/snapshot cached records cleanly via `System.Text.Json`.

## 4. Testing Conventions
- **Naming**: `MethodName_StateUnderTest_ExpectedBehavior` (e.g., `ExecuteSlot_WhenCombinationReportCached_RoutesDirectlyToDataBuilderViaFirstPath`).
- **Structure**: Arrange / Act / Assert (AAA).
- **Libraries**:
  - Test runner: `xUnit`
  - Assertions: `FluentAssertions`
  - Mocking: `NSubstitute`
