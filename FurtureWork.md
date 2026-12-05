# Future Work — V3 Scalability, PostgreSQL Caching & Operational Hardening

Status log of the V3 operational, architectural, and web-app refactoring checklist ([diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio)). **All core V3 backend, frontend, and containerization items below are now implemented and verified** (remaining post-V3 enhancements are listed at the bottom).

---

## 1. PostgreSQL Distributed Caching (`Public.rawDataCache` & `public.dataCombination`)

- [x] **Replace `InMemoryDataSourceCache` with PostgreSQL-backed `IDistributedDataCache` (`PostgresDataSourceCache`)**
  - Created two `UNLOGGED` cache tables (`raw_data_cache`, `data_combination_cache`) in squashed `InitialV3Schema`.
- [x] **Implement Non-Blocking `PG LOCK GATE` (`PENDING` / `FAILED` / `READY`)**
  - Atomic `INSERT ... ON CONFLICT DO UPDATE WHERE ... RETURNING` SQL with `locked_until_utc`, `expires_at_utc`, `Missing` outcome, and zero open DB transactions across HTTP/LLM/webhook calls.
- [x] **Prevent `FAILED` State Poisoning**
  - Enforced 30s `retry_after_utc` cooldown + max 3 attempts per slot, plus 10-minute short retryable TTL on `is_degraded` combination reports.
- [x] **Implement `Cache Control .NET` + Hangfire Cache Clearer Job**
  - Recurring `cache-control-cleanup` job deletes expired cache rows in `LIMIT 1000` batches, reclaims stale `PENDING` leases, strips `raw_mime` on `SENT` `email_queue` rows older than 14 days, and marks expired grace windows as `MISSED_WINDOW`.

---

## 2. Parallel Job Execution & Distributed Webhook Correlation

- [x] **Fan Out `StartSlotJobsJob` per User Job**
  - Fans out 1 Hangfire `"job-workers"` task per enabled `UserJob` at `15,45 * * * *` ET (15-min prepare lead window).
- [x] **Move `ApifyInFlightRunStore` from In-Memory to PostgreSQL**
  - Replaced with `in_flight_webhook_runs` + `webhook_job_waiters` (`PostgresWebhookRunStore`).
- [x] **Fix Multi-Webhook Coordination**
  - `WebhookCompletionProcessor` + `GetReadyJobsToResumeForRunAsync` resumes waiting jobs only once all pending webhook runs reach terminal state, preserving cross-run `release_immediately`.
- [x] **Add Production Webhook Timeout Reaper**
  - `WebhookTimeoutReaperJob` (`* * * * *` UTC) polls Apify as a rescue check before timing out overdue runs and unblocking waiting jobs.
- [x] **Authenticate `/api/webhooks/apify`**
  - Constant-time `X-Apify-Webhook-Secret` validation in `ApifyWebhookEndpoints` (fails closed in Production) + isolated `deploy/nginx/webhook-ingress.conf`.

---

## 3. `EmailFactory` Split, `public.emailQueue`, `Release Gate` & Deployment Topology

- [x] **Split `EmailFactory` Rendering from Amazon SES Delivery**
  - `StockEmailSystem.EmailFactory` is pure stateless MimeKit rendering (zero `AWSSDK.SimpleEmailV2`); `StockEmailSystem.EmailDelivery` owns singleton `IAmazonSimpleEmailServiceV2`, `SesTokenBucketRateLimiter`, and `ReleaseGateService`.
- [x] **Persist `public.emailQueue` in PostgreSQL**
  - Durable logged `email_queue` table with `UQ_email_queue_job_slot` unique constraint on `(job_id, et_date, time_slot)`.
- [x] **Implement `EmailQueue .NET` + `Release Gate` & Late-Arrival Handling**
  - `ReleaseSlotEmailsJob` (`0,30 * * * *` ET) atomically claims `QUEUED -> SENDING -> SENT` and records `RELEASE_REQUESTED` with 20-minute grace windows for late jobs.
- [x] **Reuse `IAmazonSimpleEmailServiceV2` Client via DI**
  - Registered as a DI singleton in `StockEmailSystem.EmailDelivery`.
- [x] **Separate Host Executables & Container Deployment Assets**
  - `StockEmailSystem.WebApi` (`UserConfigService` + `JobFactory` + Identity + Dual CSRF), `StockEmailSystem.ControlPlane`, `StockEmailSystem.JobWorker`, `frontend/` (Vue 3 + Vuetify 3 SPA), `deploy/docker/*.Dockerfile`, `deploy/nginx/*.conf`, `docker-compose.v3.yml`, and `deploy/ec2/*`.

---

## 4. Schema, Resilience & Memory Hygiene

- [x] **Normalize `services` Allowed Sources**
  - Replaced `services.accepts*` booleans with `service_allowed_sources` + web-only `public_services` & `public_datasources` catalogs.
- [x] **Explicit Partial-Failure Semantics**
  - Implemented graceful degradation (`Degraded` block notice + 10-min TTL, unavailable-service block notice, abort job without empty email on total failure).
- [x] **Retire Unbounded In-Memory Collections**
  - Removed `InMemoryDataSourceCache`, `DigestExecutionStore`, `ApifyInFlightRunStore`, and static `CombinationLocks`.

---

## 5. Documentation & Diagram Cleanup

- [x] **Fix Minor Typos in `diagrams/StockMailSystemV3.drawio`**
  - Fixed `Job Service 1`, `Hangfire Cache Clearer`, `Equivalent`, `Arbitrary Data Source` / `ArbitraryDataClient`.
- [x] **Update `architecture.md`, `AGENTS.md`, and `Agent.md`** to reflect implemented V3 architecture and commands.

---

## 6. Post-V3 Future Enhancements (Backlog)
- [ ] Real-time PostgreSQL `LISTEN/NOTIFY` push wakeup on `PG LOCK GATE` (replacing short jittered backoff polling for sync misses if high-throughput scale warrants it).
- [ ] Dedicated HTML email templating library (e.g., RazorLight / MJML) replacing string-built HTML in `MimeDigestBuilder`.
- [ ] Full Playwright E2E browser suite in CI against `docker-compose.v3.yml`.
- [ ] Upgrade `<TargetFramework>` from `net10.0` to `net11.0` once `.NET 11` SDK is installed.
- [ ] Production billing/Stripe integration backing `users.subscription_plan` (`Free` / `Pro` / `Enterprise`).
