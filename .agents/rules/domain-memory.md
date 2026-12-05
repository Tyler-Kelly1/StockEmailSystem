# Domain Memory — StockEmailSystem Components, Contracts & Invariants (V3)

## 1. Core System Modules ([diagrams/StockMailSystemV3.drawio](../../diagrams/StockMailSystemV3.drawio))

1. **PostgreSQL Data Model (Sole Shared State Boundary — `InitialV3Schema`)**:
   - **Identity & Security**: ASP.NET Core Identity tables (`AspNetUsers`, etc.) + `data_protection_keys` (PostgreSQL-persisted cookie encryption keys).
   - **`users`**: `uuid` (`Guid` PK, shared 1:1 FK `FK_users_AspNetUsers_uuid` to `AspNetUsers`), `username`, `email`, `subscription_plan` (`Free`, `Pro`, `Enterprise`).
   - **`services` + `service_allowed_sources` + `datasources`**:
     - Normalized internal catalog (`NVDA_TICKER`, `MSFT_TICKER`, `TEST_MOCK`). **Do NOT expose internal `services` CRUD endpoints via `WebApi`.**
     - **Naming Convention**: `<TARGET>_<KIND>` uppercase snake case (never encode data source names into service names).
     - `datasources.costPerRequest`: `decimal?`, left null/blank for now (internal-only spending calculation field).
   - **`public_services` + `public_datasources`**: Web-only catalog tables FK-linked to internal tables, carrying display metadata and `is_active` (retired services retain `"Retired"` badge on existing jobs; newly adding inactive services is rejected).
   - **`users_jobs` + `user_selected_services` + `user_selected_sources`**: Multiple recurring daily 24-hour `America/New_York` (ET) `:00` / `:30` jobs per user, validated atomically in `JobFactoryService` against `service_allowed_sources`.
   - **`raw_data_cache` & `data_combination_cache` (`UNLOGGED`)**: Two-layer distributed PostgreSQL caches guarded by non-blocking atomic **`PG LOCK GATE`** leases (`PENDING | READY | FAILED`, `locked_until`, `is_degraded` 10-minute retryable TTL on partial failure).
   - **`in_flight_webhook_runs` & `webhook_job_waiters`**: Durable webhook correlation across restarts and multiple replicas.
   - **`email_queue`**: Durable rendered MIME delivery queue (`QUEUED | RELEASE_REQUESTED | SENT | FAILED`) with `UQ_email_queue_job_slot` idempotency constraint on `(job_id, et_date, time_slot)`.

2. **Web Tier (`frontend/` + `StockEmailSystem.WebApi` + `StockEmailSystem.UserConfig`)**:
   - Stateless Vue 3 + Vuetify 3 + TypeScript + in-memory Pinia SPA (zero `localStorage`/`sessionStorage`) behind same-origin Nginx (`deploy/nginx/nginx.conf`).
   - ASP.NET Core Identity `HttpOnly` sliding cookies + Dual CSRF (`X-CSRF: 1` + `X-XSRF-TOKEN` rotated on login/register/logout/profile rename/password change) + JSON `401`/`403` (never `302`).

3. **Pipeline Control Plane (`StockEmailSystem.ControlPlane` + `Scheduler` + `EmailDelivery`)**:
   - Hangfire `"control-plane"` queue & Dashboard (`/hangfire`), isolated from user-facing Nginx ingress.
   - `StartSlotJobsJob` (`15,45 * * * *` ET T-15m fan-out to `"job-workers"`), `ReleaseSlotEmailsJob` (`0,30 * * * *` ET release gate), `CacheClearerJob` (`*/10 * * * *` UTC batched TTL/MIME cleanup), `WebhookTimeoutReaperJob`, and manual **Run Now** slot triggers (`00:00`–`23:30` ET).
   - Authenticated `POST /api/webhooks/apify` (constant-time `X-Apify-Webhook-Secret`, fail-closed in Production) exposed only through dedicated `deploy/nginx/webhook-ingress.conf`.
   - `StockEmailSystem.EmailDelivery` (`ReleaseGateService` + `SesTokenBucketRateLimiter` + singleton `IAmazonSimpleEmailServiceV2` + local `.eml` writer) — **ONLY host with AWS SES SDK and credentials**.

4. **Stateless Worker Pool (`StockEmailSystem.JobWorker` + `DataBuilder` + `DataService` + `EmailFactory`)**:
   - Lean .NET Generic Host (`"job-workers"` queue, zero HTTP endpoints, zero AWS SES SDK/credentials), horizontally scalable (`1..N`).
   - Executes `1 Job Service = 1 Job = 1 Email` via `JobServiceWorker`: resolves combination caches via `IDistributedDataCache` + `DataServiceResolver` (hard-typed `DatabentoClient`, `ApifyClient`, `ArbitraryDataClient` + `DeepSeekSummarizerClient` with graceful degradation), renders multipart HTML/Plain-Text MIME via pure `MimeDigestBuilder`, and inserts into `public.email_queue`.

---

## 2. Critical Domain Invariants
- **Linguistically Correct Spelling**: Always use standard spelling in code, schema, and docs (`ApifySentiment`, `ArbitraryDataClient`, `PostgreSQL`, `Databento`).
- **Financial & Cost Precision**: All Databento prices, percentage changes, and `datasources.costPerRequest` must use `decimal`. Never use `float` or `double`.
- **ET 30-Minute Time Slots**: `users_jobs.triggerTimeStamp` and cache buckets allow only 24-hour ET (`America/New_York`) `:00` and `:30` increments (`00:00`–`23:30`). Store runtime timestamps in UTC (`DateTimeOffset`).
- **Dependency Injection & Configuration ([Standards.md](../../Standards.md))**: Share state/services via DI interfaces; inject connection strings, API keys, `EndpointURL`s, `UsesWebhook`, and payload-reading `LLM Summary Prompt`s via `appsettings.test.json` and `appsettings.production.json` (plus `.env` / environment variables).
- **Legal Source Routing & Least Privilege**: Validate `user_selected_sources` against `service_allowed_sources`; keep `AWSSDK.SimpleEmailV2` and AWS SES credentials isolated strictly to `EmailDelivery` / `ControlPlane`.
- **Non-Blocking Stampede Protection & Idempotency**: Never hold open PostgreSQL transactions across external HTTP/LLM/webhook calls; enforce idempotency across `PG LOCK GATE`, webhook callbacks, `UQ_email_queue_job_slot`, and SES dispatch.
