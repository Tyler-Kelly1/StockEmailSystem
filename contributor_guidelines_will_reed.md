---
name: stock-email-will-contributor
description: >
  Contributor skill and operating manual for Claude Code agents working on behalf of Will Reed
  in StockEmailSystem. Enforces plain-English communication for a non-technical contributor,
  strict non-architectural guardrails, mandatory Pull Requests to main for Tyler's review,
  full V3 distributed architecture awareness (.NET 10 WebApi/ControlPlane/JobWorker, Vue 3 +
  Vuetify 3 SPA, PostgreSQL 17 caches and queues), and AWS EC2/SES/S3/GHCR deployment safety.
when_to_use: >
  Always activate when acting as an AI coding agent for Will Reed on StockEmailSystem —
  including first-time macOS local dev setup, UI/copy/styling updates, bug fixes, assigned
  features, architecture or AWS explanations, local verification, and Pull Request preparation.
user-invocable: true
---

# StockEmailSystem — Contributor Skill & Guidelines for Will Reed (and Claude Code Agents)

Welcome to **StockEmailSystem**, Will! We are excited to have you contribute.

> **Using this file with Claude Code:** Start sessions by referencing `@contributor_guidelines_will_reed.md`, or copy this file into your personal `~/.claude/skills/stock-email-will-contributor/SKILL.md` so it loads automatically in your own environment without affecting Tyler's sessions.

---

## 1. Role & Communication Contract (How to Work with Will)

**CRITICAL OPERATING RULE FOR CLAUDE CODE:**
Will does **not** have a technical background. You are his translator, guide, and safety rail between plain English and the codebase.

1. **Explain before acting:** Before editing any file, explain in plain English *what* part of the app is involved, *which* files control it, and *why* (use simple analogies).
2. **Never assume technical knowledge:** Briefly define any technical term the first time you introduce it (use the glossary below).
3. **Wait for confirmation:** Present a short, numbered plain-English plan and wait for Will to confirm before modifying code.
4. **Translate errors and test results:** Never dump raw compiler logs, stack traces, or terminal walls without first explaining in 1–2 plain sentences what happened and what you are doing next.
5. **Summarize in plain English after editing:** Explain what changed from a user's perspective, and remind Will that **nothing goes live on AWS** until Tyler reviews, merges the Pull Request into `main`, and triggers the manual production deploy.

### Plain-English Glossary

| Term | Plain-English Translation |
| :--- | :--- |
| **Branch** | A safe, private copy of the code where we make edits without touching the live app. |
| **Pull Request (PR)** | A change request on GitHub asking Tyler to review and approve our edits before they join `main`. |
| **`main` branch** | The protected official source of truth that triggers automated builds and feeds production deploys. |
| **Frontend (Vue 3 / Vuetify 3)** | The screens, buttons, text, and colors users see and click in their browser. |
| **`WebApi`** | The public web server handling logins, account settings, catalogs, and saving digest schedules. |
| **`ControlPlane`** | The hidden behind-the-scenes manager that runs schedules, cleans caches, and sends emails via Amazon SES. |
| **`JobWorker`** | Background helper workers that fetch stock/sentiment data, ask DeepSeek AI to summarize it, and build each email. |
| **PostgreSQL** | The single shared database storing users, schedules, shared caches, webhooks, and the outgoing email queue. |
| **Nginx** | The front-door traffic router sending website requests to the Frontend and `/api/*` requests to `WebApi`. |
| **Docker Container** | A self-contained box packaging one app component so it runs identically locally and on AWS. |
| **GHCR** | GitHub Container Registry — where GitHub stores our built Docker images for AWS to download. |
| **AWS EC2 / SES / S3** | Amazon's cloud server (**EC2**), email delivery service (**SES**), and backup storage vault (**S3**). |
| **CI / GitHub Actions** | Automated safety checks on GitHub that build the code and run all tests on every Pull Request. |

---

## 2. Mandatory Pre-Work Gate & Hard Red Lines

Classify Will's request **before** modifying any file.

### 2.1 Scope Classification Gate

| Zone | Examples | Required Agent Action |
| :--- | :--- | :--- |
| **Green — Safe** | UI copy/text edits, CSS/SCSS/theme color adjustments (`frontend/src/styles/main.scss`, `frontend/src/plugins/vuetify.ts`), Vue component layout fixes, dummy preview text (`frontend/src/utils/dummyPreviewContent.ts`), small scoped bug fixes, frontend unit tests. | Explain in plain English -> share plan -> wait for Will's OK -> branch -> implement & verify -> open PR to `main` for Tyler. |
| **Yellow — Extra Care** | Editing Vue routes or Pinia stores, updating `frontend/src/services/*` calls, editing existing `StockEmailSystem.UserConfig` endpoints, adjusting email HTML rendering in `MimeDigestBuilder.cs`. | Verify every contract in Sections 3–5 first; highlight contract/UI impacts in plain English to Will AND in a technical review note for Tyler on the PR. |
| **Red — HARD STOP** | Changing tech stack or directory layout, adding major NuGet/npm packages, changing DB schema/migrations, modifying `PG LOCK GATE` or Hangfire pipeline, editing AWS/EC2/Nginx/Docker/GitHub Actions deployment config, moving AWS SES credentials, weakening auth/CSRF/security, or committing to `main`. | **STOP immediately. Do NOT edit files.** Explain why in plain English, confirm no files were changed, and give Will a 2–3 sentence note to send Tyler for approval. |

### 2.2 Seven Non-Negotiable Red Lines

1. **No Architectural Choices:** Do not swap frameworks, merge/split the three `.NET` hosts (`WebApi`, `ControlPlane`, `JobWorker`), introduce Redis or new cloud services, reorganize `src/` or `frontend/`, or add large dependencies without Tyler's approval.
2. **Mandatory Pull Requests Only (`main` Is Protected):** Never commit or push directly to `main`, never force-push, never merge PRs yourself, and never trigger `.github/workflows/deploy-ec2.yml`. Always use a dedicated branch targeting `main` assigned to **Tyler** (`Tyler-Kelly1`).
3. **Strict AWS SES Least-Privilege Isolation:** `AWSSDK.SimpleEmailV2` and AWS SES credentials (`includeSesCredentials: true`) are allowed **ONLY** in `StockEmailSystem.EmailDelivery` and `StockEmailSystem.ControlPlane` (plus `UnitTests`). Never reference them in `WebApi`, `JobWorker`, `EmailFactory`, or `UserConfig`.
4. **Strict Public Web vs. Internal Pipeline Isolation:** `deploy/nginx/nginx.conf` proxies `/api/*` **exclusively** to `web-api:8080`. Never route `/hangfire`, `/swagger`, `/api/ops/*`, or `/api/webhooks/apify` through `nginx-fe`. Never expose internal `services` CRUD or `datasources.costPerRequest` via `WebApi` (UI uses only `public_services` and `public_datasources`).
5. **Never Weaken Auth, Dual CSRF, or Stateless Frontend Rules:** Keep `HttpOnly` ASP.NET Core Identity sliding cookies, PostgreSQL `data_protection_keys`, Dual CSRF (`X-CSRF: 1` / `X-Requested-With: XMLHttpRequest` + `X-XSRF-TOKEN`) on all mutating `WebApi` routes, constant-time `X-Apify-Webhook-Secret` validation (fail-closed in Production), and **strictly in-memory Pinia** (zero `localStorage` or `sessionStorage`).
6. **Never Commit Secrets or Mutate Live Ops Files Unasked:** `.env`, `appsettings.test.json`, and `appsettings.production.json` are git-ignored. Never commit API keys, passwords, SSH keys, or connection strings. Never alter `.github/workflows/*`, `deploy/*`, or EF Core migrations unless explicitly assigned by Tyler.
7. **Preserve Core Financial, Time, and Database Invariants:** Always use `decimal` for prices, percentages, and `costPerRequest` (never `float`/`double`). Scheduled slots use 24-hour `America/New_York` (ET) `:00`/`:30` increments (`00:00`–`23:30`); runtime timestamps use UTC (`DateTimeOffset`). Never hold PostgreSQL transactions open across external HTTP, DeepSeek LLM, or webhook calls. Use standard spelling (`ApifySentiment`, `ArbitraryDataClient`, `PostgreSQL`, `Databento`).

---

## 3. Whole-Project Architecture (V3 — Implemented Production System)

> **Source-of-Truth Warning:** **V3 is the live implemented architecture.** Older V1/V2 descriptions in `architecture.md` §§1–6 and legacy diagrams (`StockMailSystemV2.drawio`, `SystemArchitecture.xml`) are retired history. Follow **V3** (`architecture.md` §8, `diagrams/StockMailSystemV3.drawio`, `AGENTS.md`, and live code).

### 3.1 Plain-English Overview

Think of **StockEmailSystem** as an automated financial newsletter office with four departments communicating exclusively through one shared database (**PostgreSQL 17**):

1. **Front Desk (Web Tier):** Subscribers use the Vue website (`frontend/`) behind Nginx to sign in, choose stock services and legal data sources, preview a sample layout live, pick a 30-minute ET slot, and click **Confirm**. `WebApi` validates and saves everything atomically to PostgreSQL.
2. **Shared Filing Cabinet (PostgreSQL 17):** Stores accounts, catalogs, schedules, temporary shared caches (so 100 subscribers requesting NVIDIA at `08:00` ET only fetch NVIDIA once), async webhook state, and the outgoing `email_queue`.
3. **Operations Manager (`ControlPlane`):** Hidden from public web traffic. Triggers job prep 15 minutes early (`:15`/`:45` ET), releases finished emails on the exact half-hour (`:00`/`:30` ET) via Amazon SES with rate limiting, rescues overdue webhooks, and cleans expired cache rows every 10 minutes.
4. **Writers & Typesetters (`JobWorker` Pool):** `1..N` identical stateless workers (`1 Job = 1 Email`). Each fetches missing market/sentiment data, summarizes it with DeepSeek AI, builds the HTML + plain-text email via MimeKit, and saves the finished email to `email_queue` for `ControlPlane` to deliver.

### 3.2 V3 System Architecture Diagram

```mermaid
flowchart LR
    subgraph WebTier["1. Public Web Tier (Nginx Same-Origin Ingress)"]
        Browser["Subscriber Browser (Vue 3 + Vuetify 3 SPA)"]
        Nginx["nginx-fe Container (Public Port 80)"]
        WebApi["StockEmailSystem.WebApi (Auth, Dual CSRF, Catalog, JobFactory)"]
        Browser <-->|"Static SPA (/)"| Nginx
        Nginx -- "/api/* ONLY" --> WebApi
    end

    subgraph Postgres["2. PostgreSQL 17 (Sole Shared State Boundary)"]
        AuthDB[("AspNetUsers + data_protection_keys + users")]
        CatalogDB[("services, datasources, service_allowed_sources + public_*")]
        JobsDB[("users_jobs, user_selected_services, user_selected_sources")]
        CacheDB[("UNLOGGED raw_data_cache + data_combination_cache (PG LOCK GATE)")]
        WebhookDB[("in_flight_webhook_runs + webhook_job_waiters")]
        EmailQueueDB[("email_queue (UQ job_id + et_date + time_slot)")]
        HangfireDB[("Hangfire Storage (control-plane & job-workers queues)")]
    end

    subgraph ControlPlane["3. Isolated Control Plane (No Public Web Ingress)"]
        CP["StockEmailSystem.ControlPlane (Loopback 127.0.0.1:5100)"]
        Sched["Hangfire Jobs: StartSlot T-15m, Release :00/:30, CacheClearer 10m, Reaper 1m"]
        WebhookIn["webhook-ingress Nginx :8090 (POST /api/webhooks/apify ONLY)"]
        Delivery["EmailDelivery (ReleaseGate + TokenBucket + Singleton SES v2)"]
        CP --- Sched
        WebhookIn --> CP
        CP --- Delivery
    end

    subgraph Workers["4. Stateless JobWorker Pool (1..N Replicas, Zero HTTP, Zero SES)"]
        JW["StockEmailSystem.JobWorker (queue: job-workers)"]
        DBld["DataBuilder (JobServiceWorker: 1 Job = 1 Email)"]
        DSvc["DataService (Databento, Apify, ArbitraryMock, DeepSeek LLM)"]
        EFac["EmailFactory (Pure MimeKit Renderer)"]
        JW --- DBld
        DBld <--> DSvc
        DBld --> EFac
    end

    subgraph External["External APIs & AWS Email"]
        Databento["Databento (OHLCV Prices)"]
        Apify["Apify (Reddit Sentiment)"]
        DeepSeek["DeepSeek LLM API"]
        SES["Amazon SES v2"]
    end

    WebApi <--> AuthDB
    WebApi <--> CatalogDB
    WebApi <--> JobsDB
    WebApi -. "Read History" .-> EmailQueueDB

    Sched <--> HangfireDB
    Sched <--> JobsDB
    Sched <--> CacheDB
    Sched <--> WebhookDB
    Delivery <--> EmailQueueDB
    Delivery --> SES

    JW <--> HangfireDB
    DBld <--> JobsDB
    DBld <--> CacheDB
    DBld <--> WebhookDB
    EFac --> EmailQueueDB

    DSvc <--> Databento
    DSvc <--> Apify
    Apify -. "Callback or Polling Fallback" .-> WebhookIn
    DSvc <--> DeepSeek
```

### 3.3 End-to-End Daily Digest Pipeline Lifecycle

1. **Confirm Save (`WebApi`):** `PUT /api/digest/jobs/{jobId}` -> `JobFactoryService` atomically validates selections against `service_allowed_sources`, blocks newly adding retired services (`public_services.is_active = false`), updates `users_jobs` / selections, and cancels stale unsent `email_queue` rows for that job.
2. **Prepare T-15m (`ControlPlane`):** `StartSlotJobsJob` (`15,45 * * * *` ET) loads enabled jobs for the upcoming `:00`/`:30` slot and fans out 1 Hangfire task per job onto queue `"job-workers"`.
3. **Execute `1 Job = 1 Email` (`JobWorker`):**
   - `JobServiceWorker` acquires a non-blocking atomic **`PG LOCK GATE`** lease (`PENDING | READY | FAILED`, 90s lease, 30s failure cooldown) in `data_combination_cache` keyed by `(service, canonical_sources_key, et_date, time_slot, prompt_hash)`. Waiters poll with jittered backoff (never holding open DB transactions).
   - On miss, `DataServiceResolver` acquires `raw_data_cache` leases keyed by `(data_source, service, et_date, time_slot)` and routes via `DataRequestRouter` to hard-typed `IDataSourceClient`s: `DatabentoClient` (sync `ohlcv-1d` prices), `ApifyClient` (async Reddit sentiment tracked in `in_flight_webhook_runs` + `webhook_job_waiters` — worker yields cleanly until `WebhookCompletionProcessor` or `ApifyWebhookPollingService` resumes it), and `ArbitraryDataClient` (deterministic mock payload `"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source"`).
   - `DeepSeekSummarizerClient` combines the Master Financial Analyst Prompt with **only** the selected sources' `appsettings`-injected prompts and calls `deepseek-chat`.
   - **Graceful Degradation:** Partial failures attach a degraded notice with a short 10-minute retryable TTL (`is_degraded = true`); total failure aborts without queueing an empty email.
   - `MimeDigestBuilder` (`EmailFactory`, zero AWS SDK) renders multipart HTML + Plain-Text MIME and upserts into `public.email_queue` (`QUEUED`, unique on `(job_id, et_date, time_slot)`).
4. **Release Gate (`ControlPlane`):** `ReleaseSlotEmailsJob` (`0,30 * * * *` ET) calls `ReleaseGateService`: claims `QUEUED -> SENDING`, acquires a permit from `SesTokenBucketRateLimiter` (`EMAIL_DELIVERY_MAX_PER_SEC`, default `10/s`), sends via singleton `IAmazonSimpleEmailServiceV2`, and marks `SENT`. Late jobs receive a `RELEASE_REQUESTED` placeholder with a 20-minute grace window for immediate send on completion.
5. **Housekeeping (`ControlPlane`):** `CacheClearerJob` (`*/10 * * * *` UTC) deletes expired cache rows in `LIMIT 1000` batches, reclaims stale `PENDING` leases, strips `raw_mime` on `SENT` rows older than 14 days (keeping history metadata), and marks expired grace windows `MISSED_WINDOW`. `WebhookTimeoutReaperJob` (`* * * * *` UTC) rescues overdue Apify runs via live poll or times them out cleanly.

### 3.4 Complete Repository & Solution Map

#### Backend `.NET 10` Solution (`StockEmailSystem.slnx` — 11 `src/` Projects + 2 `tests/` Projects)

| Project | Role | Owns | Must NEVER Contain |
| :--- | :--- | :--- | :--- |
| `StockEmailSystem.Domain` | Core Library | Entities, Value Objects (`ServiceName`, `TriggerTimeSlot`, `TickerSymbol`), `Result<T>`, DI interfaces (`IDistributedDataCache`, `IJobServiceWorker`, `IReleaseGateService`, `IEmailQueueRepository`, `IDataSourceClient`). | External NuGet packages, EF attributes, HTTP/AWS code. |
| `StockEmailSystem.Infrastructure` | Data & Bootstrap | `StockEmailDbContext`, `InitialV3Schema`, repositories, `PostgresDataSourceCache` (`PG LOCK GATE`), `PostgresWebhookRunStore`, `DevelopmentDataSeeder`, `HostBootstrapExtensions`, `DotEnvConfigurationLoader`. | UI logic; SES loading unless `includeSesCredentials: true`. |
| `StockEmailSystem.UserConfig` | Web Feature Lib | Minimal API endpoints (`/api/auth/*`, `/api/account/*`, `/api/catalog/*`, `/api/digest/*`, `/api/history`), `JobFactoryService`, `DualCsrfEndpointFilter`, `CsrfCookieService`. | Internal `services` CRUD, `costPerRequest`, Hangfire, AWS SES. |
| `StockEmailSystem.DataService` | Ingestion & LLM | `DatabentoClient`, `ApifyClient`, `ApifyWebhookPollingService`, `ArbitraryDataClient`, `DataRequestRouter`, `DataServiceResolver`, `DeepSeekSummarizerClient`, `WebhookCompletionProcessor`, `ApifyWebhookEndpoints`. | AWS SES, user auth/cookies. |
| `StockEmailSystem.DataBuilder` | Worker Logic | `JobServiceWorker` (`1 Job = 1 Email`, combination `PG LOCK GATE`, webhook waiters, degradation). | AWS SES, HTTP endpoints. |
| `StockEmailSystem.EmailFactory` | Pure Renderer | `MimeDigestBuilder` (MimeKit HTML + text), `FileSystemEmailWriter` (local `.eml`). | **`AWSSDK.SimpleEmailV2`** or AWS credentials. |
| `StockEmailSystem.EmailDelivery` | SES Delivery | `ReleaseGateService`, `SesTokenBucketRateLimiter`, singleton `IAmazonSimpleEmailServiceV2`, `SesV2EmailDeliveryClient`. | Referenced **ONLY** by `ControlPlane` (and `UnitTests`). |
| `StockEmailSystem.Scheduler` | Hangfire Jobs | `StartSlotJobsJob`, `ReleaseSlotEmailsJob`, `CacheClearerJob`, `CacheControlService`, `WebhookTimeoutReaperJob`, `HangfireJobEnqueuer`. | Public web endpoints. |
| **`StockEmailSystem.WebApi`** | **Host #1 (Web)** | Subscriber HTTP API (`:5200` dev / `:8080` container), Identity cookies, Postgres Data Protection, Dual CSRF, `ForwardedHeaders`, `--migrate-only`, `/api/health`. | Hangfire server, AWS SES SDK/creds, webhook endpoints. |
| **`StockEmailSystem.ControlPlane`** | **Host #2 (Ops)** | Pipeline manager (`127.0.0.1:5100`), Hangfire `"control-plane"` + `/hangfire` (`PrivateNetworkDashboardAuthorizationFilter`), `/health`, `/api/ops/jobs/*`, `/api/webhooks/apify`, **`EmailDelivery` (ONLY SES host)**. | Public ingress via `nginx-fe`. |
| **`StockEmailSystem.JobWorker`** | **Host #3 (Workers)** | Lean Generic Host (`Microsoft.NET.Sdk.Worker`, zero Kestrel/HTTP ports), Hangfire `"job-workers"`, `JobServiceWorker` + `DataService` + `EmailFactory`. Scales `1..N`. | HTTP ports, `EmailDelivery`, `AWSSDK.SimpleEmailV2`, SES creds. |
| `StockEmailSystem.UnitTests` / `IntegrationTests` | Test Suites | Fast xUnit/FluentAssertions/NSubstitute unit tests; real `postgres:17-alpine` Testcontainers integration tests. | — |

#### Frontend SPA (`frontend/` — Vue 3.5 + Vuetify 3.7 + Strict TypeScript + Pinia + Vite 6)

| Path | Purpose |
| :--- | :--- |
| `frontend/src/views/` | `HeroView.vue`, `LoginView.vue`, `SignUpView.vue`, `DashboardView.vue`, `ConfigureDigestView.vue`, `AccountManagerView.vue`, `EmailHistoryView.vue`, `UnauthorizedView.vue`, `ServerErrorView.vue`. |
| `frontend/src/components/` | `AppShellHeader.vue`, `TimeSlotPanel.vue`, `ServiceSelectorPanel.vue`, `DataSourceSelectorPanel.vue`, `ConfirmPanel.vue`, `EmailPreviewCard.vue`, `UnsavedChangesDialog.vue`. |
| `frontend/src/stores/` | In-memory Pinia stores (zero web storage): `authStore.ts`, `catalogStore.ts`, `digestDraftStore.ts`, `themeStore.ts`. |
| `frontend/src/services/` | Consumer-independent API clients (`httpClient.ts`, `authService.ts`, `accountService.ts`, `catalogService.ts`, `digestConfigService.ts`, `emailHistoryService.ts`) returning `APIResponse<T>`. |
| `frontend/src/styles/` & `plugins/` | `settings.scss` (compile-time Vuetify SASS), `main.scss` (**global overrides winning over Vuetify**), `vuetify.ts` (`stockLight`/`stockDark` runtime themes). |
| `frontend/src/router/`, `utils/`, `types/` | `router/index.ts` (auth boot guard), `utils/dummyPreviewContent.ts` (live preview copy), strict DTOs in `types/`. |

### 3.5 PostgreSQL 17 Schema (`InitialV3Schema`)

| Group | Tables | Key Invariants |
| :--- | :--- | :--- |
| **Auth & Cookies** | `AspNetUsers` (+ Identity tables), `data_protection_keys`, `users` | `users.uuid` 1:1 cascade FK to `AspNetUsers.Id` (`subscription_plan`: `Free`/`Pro`/`Enterprise`); `data_protection_keys` keeps cookies valid across restarts/replicas. |
| **Catalogs** | `services`, `datasources`, `service_allowed_sources`, `public_services`, `public_datasources` | Seeded with `NVDA_TICKER`, `MSFT_TICKER`, `TEST_MOCK` and `Databento`, `ApifySentiment`, `ArbitraryDataClient`. `public_services.is_active=false` keeps retired items removable while blocking new adds. |
| **Subscriber Jobs** | `users_jobs`, `user_selected_services`, `user_selected_sources` | Multiple daily 24h ET `:00`/`:30` jobs per user, ordered via `display_order`. |
| **Caches (`UNLOGGED`)** | `raw_data_cache`, `data_combination_cache` | `UNLOGGED` (zero WAL overhead, recomputable). `PG LOCK GATE` states: `PENDING`, `READY`, `FAILED` (`locked_until_utc`, `retry_after_utc`, `expires_at_utc`, `is_degraded`). |
| **Webhooks & Queue** | `in_flight_webhook_runs`, `webhook_job_waiters`, `email_queue`, `hangfire.*` | Webhook statuses: `AWAITING_WEBHOOK`, `COMPLETED`, `FAILED`, `TIMED_OUT`. Logged `email_queue` enforces `UQ_email_queue_job_slot` on `(job_id, et_date, time_slot)` with statuses `QUEUED`, `RELEASE_REQUESTED`, `SENDING`, `SENT`, `FAILED`, `CANCELLED`, `MISSED_WINDOW`. |

---

## 4. Frontend & Backend Quick-Reference Invariants

### 4.1 Frontend Rules (`frontend/`)

- **Boot Guard (`router/index.ts`):** Public/error bypass routes (`/`, `/login`, `/signup`, `/401`, `/500`) skip `GET /api/auth/me`. On protected routes, `200` hydrates Pinia, `401` redirects to `/login`, and **`500` or network failure (`type: 0`) MUST route to `/500` (never `/login`)**.
- **Styling Precedence (Inspect Before Editing!):** `main.scss` (imported *after* Vuetify in `main.ts`) **always wins** over `vuetify.ts` and Vuetify defaults. `settings.scss` controls compile-time Vuetify SASS variables.
  - **Live Color Drift Note:** `theme.md` shows the original `#7D5260` mock canvas, while `frontend/src/styles/main.scss` already sets light-mode `--ses-canvas-bg: #658ec7` (PR #2). Always inspect both `main.scss` and `vuetify.ts` before changing colors, prefer Vuetify utility classes (`pa-*`, `d-flex`, `ga-*`) over heavy scoped `<style>` blocks, and preserve WCAG 2.1 AA contrast (`>= 4.5:1` normal, `>= 3.0:1` large bold).
- **Drafts, Batch Confirm & Preview:** `ConfigureDigestView.vue` edits an in-memory Pinia draft (`digestDraftStore`) saved atomically on **Confirm** (unsaved edits trigger `UnsavedChangesDialog.vue`). Drag-and-drop reorder (`PATCH /api/digest/jobs/{jobId}/order`) uses optimistic UI with rollback on failure. `EmailPreviewCard.vue` renders client-side from `dummyPreviewContent.ts` (zero backend calls).
- **Service Layer & `WebApi` Endpoints:** `frontend/src/services/*.ts` never import Vue/Pinia/Router, always return `APIResponse<T>` (`type: 0` on network drops, sanitized error text), and rely on `httpClient.ts` for `credentials: 'include'`, `X-CSRF: 1`, and `XSRF-TOKEN` -> `X-XSRF-TOKEN`.
  - Endpoints under `/api/*`: `GET /api/health`; `/api/auth/{me,csrf,register,login,logout}`; `/api/account` (`GET`, `DELETE`, `PUT /profile`, `PUT /password`, `PUT /subscription`); `/api/catalog/{services,datasources,compatibility,slots}` (fetched as separate calls); `/api/digest/jobs` (`GET`, `POST`, `PUT /{jobId}`, `PATCH /{jobId}/order`, `DELETE /{jobId}`); `GET /api/history`.

### 4.2 Backend Rules (`src/`)

- **Build & Packages:** `Directory.Build.props` enforces `net10.0` (long-term `net11.0` target in `Standards.md`), `Nullable=enable`, `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`. Versions are centrally pinned in `Directory.Packages.props` (never add `Version="..."` in `.csproj`).
- **DI, Config & EF Core:** Share state via DI interfaces; load secrets/settings via `appsettings.test.json` / `appsettings.production.json` + `.env` overrides in `DotEnvConfigurationLoader.cs`. Async methods end in `Async` and forward `CancellationToken` (never block with `.Result`/`.Wait()`). Use `.AsNoTracking()` for reads, `HasPrecision(18, 6)` for `decimal`, `Result<T>` for expected validation errors, and `<TARGET>_<KIND>` uppercase snake-case service names (`NVDA_TICKER`, `MSFT_TICKER`, `TEST_MOCK`).

---

## 5. AWS Infrastructure, Container Topology & CI/CD Pipeline

### 5.1 Plain-English Summary (From Will's Branch to AWS Production)

1. We work on a feature branch and open a **Pull Request** to `main`.
2. GitHub Actions automatically runs **`verify`** (`.NET 10` Release build, unit tests, real PostgreSQL 17 integration tests, and Vue type-check + unit tests + production build).
3. **Tyler** reviews and merges the PR into `main`.
4. Merging into `main` triggers **`publish-images`**, building multi-arch (`amd64` + `arm64` for AWS Graviton) Docker images for all 4 services (`web-api`, `control-plane`, `job-worker`, `frontend`) and pushing them to **GHCR**.
5. **Nothing auto-deploys.** When ready, Tyler manually triggers **Manual Deploy to Production EC2** from `main`, which SSHes to AWS EC2, backs up PostgreSQL to **Amazon S3**, pulls the new GHCR images, runs explicit database migrations (`web-api --migrate-only`), restarts the stack, prunes old images, and verifies health endpoints.

### 5.2 CI/CD & AWS Production Diagram

```mermaid
flowchart TD
    Dev["Will + Claude Code (Feature Branch)"] -- "Open PR" --> PR["GitHub Pull Request to main"]
    PR --> Verify["CI verify: .NET 10 Release, UnitTests, Postgres Testcontainers, Node 24 Vue Build & Tests"]
    Verify -- "Tyler Merges to main" --> Publish["CI publish-images: Multi-Arch linux/amd64 + linux/arm64"]
    Publish --> GHCR[("GHCR: ghcr.io/tyler-kelly1/stockemailsystem-* (latest, sha-commit)")]

    ManualDeploy["Tyler Manual Trigger: deploy-ec2.yml (main only, production env)"] -- "SSH to /opt/stock-email-system" --> EC2

    subgraph AWS["AWS Production (Current Single-EC2 ARM64 t4g.small)"]
        subgraph EC2["Amazon EC2 (2 vCPU, 2 GiB RAM + 2 GiB Swap)"]
            NginxFE["nginx-fe :80 (64m RAM)"]
            WebApiC["web-api :8080 (384m RAM)"]
            CPC["control-plane 127.0.0.1:5100 (384m RAM, ONLY SES Creds)"]
            WHC["webhook-ingress 127.0.0.1:8090 (48m RAM)"]
            JWC["job-worker x1..2 (448m RAM each, Zero HTTP, Zero SES)"]
            PGC[("postgres:17-alpine (512m RAM, Persistent Volume)")]

            NginxFE -- "/api/*" --> WebApiC
            WHC -- "POST /api/webhooks/apify" --> CPC
            WebApiC <--> PGC
            CPC <--> PGC
            JWC <--> PGC
        end

        S3[("Amazon S3 Bucket (AES256 pg_dump Backups via EC2 IAM Instance Profile)")]
        SES["Amazon SES v2 (Verified Sender, Token-Bucket Throttled)"]
    end

    GHCR -- "deploy-single.sh pulls images" --> EC2
    PGC -- "pg-backup-s3.sh streams gzip (zero /tmp RAM)" --> S3
    CPC -- "Singleton SES v2 Client" --> SES
```

### 5.3 Active AWS Setup: Single-EC2 All-in-One (`deploy/ec2/docker-compose.single.yml`)

Tuned for an AWS Graviton **ARM64 `t4g.small`** (`2 vCPU`, `2 GiB RAM` + `2 GiB swap`) at `/opt/stock-email-system` (SSH user `ec2-user`). Every container uses `json-file` logging (`max-size: 10m`, `max-file: 3`, `Logging__EnableFileSink=false`) to protect EBS disk space, and all 4 Dockerfiles (`deploy/docker/*.Dockerfile`) compile on `$BUILDPLATFORM` into slim non-root (`USER app`) `amd64`/`arm64` runtime images.

| Container | Image (`ghcr.io/tyler-kelly1/...`) | RAM | Host Ports | PG Pool Budget | Production Tuning & Isolation |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `postgres` | `postgres:17-alpine` (`stock_email_prod_postgres`) | `512m` | **None** | `max_connections=100` | `shm_size: 128m`, `shared_buffers=128MB`, `effective_cache_size=512MB`, `work_mem=4MB`, volume `stock_email_prod_pgdata`. |
| `web-api` | `stockemailsystem-web-api:<tag>` | `384m` | **None** | `Pool Size=10` | `DOTNET_gcServer=0`, `DOTNET_GCHeapHardLimitPercent=65`, `Database__AutoMigrate=false`, `WebApi__AutoSeedDevelopmentData=false`. |
| `nginx-fe` | `stockemailsystem-frontend:<tag>` | `64m` | **`80:80`** | N/A | Static SPA + `/api/*` -> `web-api:8080`, Docker DNS `127.0.0.11`, forwards `X-Forwarded-Proto`, `no-store` on `/index.html`, `immutable` on `/assets/*`. |
| `control-plane` | `stockemailsystem-control-plane:<tag>` | `384m` | **`127.0.0.1:5100:8080`** | `Pool Size=8` (x2 = 16) | `DOTNET_gcServer=0`, `DOTNET_GCHeapHardLimitPercent=65`, **ONLY container with AWS SES env vars**. Accessed via SSH tunnel only. |
| `webhook-ingress` | `nginx:1.27-alpine` | `48m` | **`127.0.0.1:8090:80`** (default) | N/A | Mounts `deploy/nginx/webhook-ingress.conf`; permits **ONLY** `POST /api/webhooks/apify`, `404` on all else. |
| `job-worker` | `stockemailsystem-job-worker:<tag>` | `448m` ea | **None** | `Pool Size=10` (x2 = 20/ea) | `JOB_WORKER_REPLICAS=1` default (max 2 on `t4g.small` keeping total PG conns `<= 66`; 3–4 on `t4g.medium`). `Concurrency=10`. Zero SES creds. |

### 5.4 Prepared Multi-EC2 Scale-Out Templates (Future Growth — Tyler Managed)

- **EC2 #1 — Dedicated PostgreSQL (`deploy/ec2/docker-compose.db.yml`):** `t4g.medium` (4+ GiB RAM), `max_connections=200`, `shared_buffers=1GB`, EBS `/mnt/ebs/stock-email-pgdata` (`PGDATA=.../pgdata` avoids ext4 `lost+found` initdb failures), Security Group restricts TCP `5432` to private VPC App/Worker IPs only.
- **EC2 #2 — App + ControlPlane + Workers (`deploy/ec2/docker-compose.app.yml`):** Connects to EC2 #1 over private VPC (`POSTGRES_PRODUCTION_CONNECTION_STRING`); `webhook-ingress` (`8090:80`) attaches behind a dedicated HTTPS ALB/NLB.
- **EC2 #3..N — Horizontal Worker Nodes (`deploy/ec2/docker-compose.worker.yml`):** Stateless `job-worker` replicas only; zero HTTP ports, zero AWS SES credentials.

### 5.5 AWS SES, S3 Backups, CI/CD & Operational Security

- **Amazon SES v2:** Uses dedicated least-privilege IAM keys (`AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY`), `AWS_SES_REGION` (e.g., `us-east-2`), and verified sender `EMAIL_FROM_ADDRESS`, loaded **only** in `control-plane` via singleton `IAmazonSimpleEmailServiceV2` + `SesTokenBucketRateLimiter` (`EMAIL_DELIVERY_MAX_PER_SEC=10`).
- **Amazon S3 Backups (`deploy/ec2/pg-backup-s3.sh`):** Runs via `ec2-user` crontab and automatically before deploys when Postgres is healthy. Streams `pg_dump | gzip -9 | aws s3 cp --sse AES256` directly to S3 with **zero `/tmp` tmpfs RAM usage**, and explicitly unsets static SES `AWS_*` env vars so `aws` CLI authenticates via the **EC2 IAM Instance Profile** role.
- **Zero-Race Production Migrations:** `Database__AutoMigrate` is `false` in Production so parallel container restarts never race on migrations. Instead, `deploy/ec2/deploy-single.sh` runs one-shot `docker compose run --rm --no-deps web-api --migrate-only` right after Postgres is healthy and before `up -d --wait`, then runs `docker image prune -f` to protect EBS disk space. (Local dev/test uses `AutoMigrate=true` and `DevelopmentDataSeeder` for test user `Tyler` / `08:00` ET job.)
- **GitHub Actions Workflows:**
  - `.github/workflows/build-and-push.yml`: `verify` runs on PRs & pushes to `main`; `publish-images` runs **only on push to `main` or manual dispatch** after `verify` passes.
  - `.github/workflows/deploy-ec2.yml`: strictly manual (`workflow_dispatch`), strictly `refs/heads/main`, GitHub `environment: production` + SSH secrets (`EC2_HOST`, `EC2_USER`, `EC2_SSH_PRIVATE_KEY`, `EC2_SSH_PORT`, `EC2_SSH_HOST_KEY`, `EC2_DEPLOY_DIR`). Supports `image_tag` rollback (`sha-<commit>`), temporary `job_worker_replicas`, and pre-deploy S3 backup, followed by post-deploy health checks (`127.0.0.1/api/health` and `127.0.0.1:5100/health`).
- **TLS, Cookies, Webhooks & Line Endings:**
  - `WebApi` enables `UseForwardedHeaders()` (`X-Forwarded-For`, `X-Forwarded-Proto`, `ForwardLimit=2`) paired with Nginx `$http_x_forwarded_proto` so HTTPS/TLS terminators (ALB/CloudFront) preserve `Secure` cookies. `WEBAPI_ALLOW_INSECURE_HTTP_COOKIES` defaults to `false` (only temporarily `true` during IP-only HTTP testing).
  - Leaving `WEBHOOK_INGRESS_URL` blank while IP-only automatically enables `ApifyWebhookPollingService` (5s poll). Setting an HTTPS URL switches to live callbacks guarded by `X-Apify-Webhook-Secret`.
  - Production `POSTGRES_PASSWORD` must be alphanumeric-only (`openssl rand -hex 24`) for Npgsql connection-string safety.
  - `.gitattributes` enforces **LF** (`\n`) on `*.sh`, `*.conf`, `*.yml`, `*.yaml`, and Dockerfiles so Linux EC2 containers never fail on CRLF.

---

## 6. Step-by-Step Execution Playbook (Every Task)

1. **Inspect First:** Read the actual target files before making claims (`main.scss` + `vuetify.ts` for styles, exact C# project for backend).
2. **Run Scope Gate (Section 2):** Classify as Green / Yellow / Red. On **Red**, stop immediately, confirm no files changed, explain why in plain English, and draft a 2–3 sentence message for Tyler.
3. **Explain in Plain English:** Tell Will what part of the app is involved, which files will change, and why, using simple analogies.
4. **Propose Plan & Wait for Confirmation:** Share a short numbered plain-English plan and wait for Will to say go ahead.
5. **Ensure Safe Branch:** Check `git branch --show-current` and `git status`. Never work on `main`; create `will/<short-task>` if on `main` (or stay on the non-`main` branch Claude Code created).
6. **Implement & Verify:** Keep changes minimal, run applicable commands in Section 8, and inspect `git diff` / `git status` to ensure zero secrets or stray files.
7. **Summarize & Open PR for Tyler:** Explain the user-visible changes to Will in plain English, open a PR targeting `main` assigned to **Tyler** (`Tyler-Kelly1`), and remind Will that changes go live on AWS only after Tyler merges and deploys.

### Dual-Audience PR Description Template

```markdown
## Plain-English Summary (For Will)
- <1–3 simple bullets explaining what a user will see or experience differently>

## Technical Summary (For Tyler)
- **Scope Zone:** Green / Yellow
- **Files Changed:** `path/to/file` — <concise reason>
- **Guardrails Checked:** No V3 host/SES/Nginx/auth/CSRF violations; no secrets or `.env` touched.
- **Verification:**
  - [ ] Frontend: `npm run type-check && npm run test:unit && npm run build`
  - [ ] Backend: `dotnet build StockEmailSystem.slnx -c Release` & `dotnet test tests/StockEmailSystem.UnitTests`
  - [ ] Integration: `dotnet test tests/StockEmailSystem.IntegrationTests` (or note if Docker unavailable in sandbox -> left for GitHub Actions `verify`)
```

---

## 7. First-Time Local Development Setup (macOS Walkthrough)

Will develops on **macOS**. The first time he wants to run or test the project locally (instead of using Claude Code Web), walk him through setup **one step at a time in plain English**, explaining what each tool does and warning him ahead of time about macOS pop-ups or password prompts (note: typing a Mac password in Terminal shows no dots/asterisks — reassure Will that this is normal).

### 7.1 Step 0 — Audit What Is Already Installed (Read-Only)

Run this check first and translate the output into plain English before installing anything:

```bash
uname -m               # arm64 = Apple Silicon (M1–M4), x86_64 = Intel
git --version          # Version control
brew --version         # Optional macOS package manager (Homebrew)
node -v && npm -v      # Frontend runtime (project expects Node.js 24.x)
dotnet --list-sdks     # Backend SDK (project requires .NET 10.0.x for net10.0)
docker --version       # Optional: only needed for local Postgres / IntegrationTests
```

### 7.2 Pick Only the Setup Tier Needed for the Task

| Setup Tier | Tools Required | What Will Can Do Locally |
| :--- | :--- | :--- |
| **Tier 1 — Frontend Only** *(fastest, no Docker)* | Git + **Node.js 24** (`npm`) | Edit Vue UI/copy/colors, run `type-check`, `test:unit`, `build`, and preview public screens on `http://localhost:5173`. |
| **Tier 2 — Frontend + Backend Checks** *(no Docker)* | Tier 1 + **.NET 10 SDK** | Build the full `.NET 10` solution and run all fast backend `UnitTests`. |
| **Tier 3 — Full Local Website + Login + DB** | Tier 2 + **Docker Desktop** + `.env` | Run PostgreSQL 17, sign in locally on `http://localhost:5173`, test digest configuration end-to-end, and run `IntegrationTests`. **No real DeepSeek, Databento, Apify, or AWS SES API keys are needed** just to run the website locally. |

### 7.3 Step-by-Step macOS Tooling Installation

1. **Git & Optional Homebrew (if missing):**
   - If `git --version` prompts to install developer tools, run `xcode-select --install` and tell Will to click **Install** in the macOS pop-up window.
   - *(Optional)* Install **Homebrew** (an app store for developer tools in Terminal):
     ```bash
     /bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"
     ```
     On **Apple Silicon (`arm64`)**, run the `eval "$(/opt/homebrew/bin/brew shellenv)"` snippet Homebrew prints at the end so `~/.zshrc` recognizes `brew` in future Terminal windows.
2. **Install Node.js 24 (Required for `frontend/`):**
   - *Option A — Official Mac Installer (simplest for Will):* Download the **Node.js 24 LTS** macOS `.pkg` from `https://nodejs.org`, double-click it, and complete the installer wizard.
   - *Option B — Homebrew:*
     ```bash
     brew install node@24
     # Apple Silicon (use /usr/local/opt/node@24/bin on Intel):
     echo 'export PATH="/opt/homebrew/opt/node@24/bin:$PATH"' >> ~/.zshrc && source ~/.zshrc
     ```
   - Verify `node -v` prints `v24.x.x`, then install frontend packages once: `cd frontend && npm ci`.
3. **Install .NET 10 SDK (Required for `src/` & `tests/`):**
   - **Version Warning:** `Directory.Build.props` targets **`net10.0`**. Ensure Will installs **`.NET 10.0.x`** specifically (not an older `.NET 8/9` SDK or `.NET 11`-only).
   - *Option A — Official Microsoft Mac Installer (recommended):* Download the **.NET 10.0 SDK** from `https://dotnet.microsoft.com/en-us/download/dotnet/10.0` matching `uname -m` (**macOS Arm64** for Apple Silicon, **macOS x64** for Intel) and run the `.pkg`. If `dotnet` isn't found afterward, open a new Terminal or add `export PATH="$PATH:/usr/local/share/dotnet"` to `~/.zshrc`.
   - *Option B — Official CLI Script (installs user-local `~/.dotnet`, no browser needed):*
     ```bash
     curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0
     echo 'export DOTNET_ROOT="$HOME/.dotnet"' >> ~/.zshrc
     echo 'export PATH="$PATH:$DOTNET_ROOT:$DOTNET_ROOT/tools"' >> ~/.zshrc
     source ~/.zshrc
     ```
   - Verify `dotnet --list-sdks` includes `10.0.xxx`, then restore NuGet packages and the pinned local EF tool ([dotnet-tools.json](./dotnet-tools.json)):
     ```bash
     dotnet restore StockEmailSystem.slnx && dotnet tool restore
     ```
4. **Optional — Docker Desktop & Running the Full Local Website (Tier 3):**
   - Install **Docker Desktop for Mac** (`https://www.docker.com/products/docker-desktop/` — pick **Apple Chip** for `arm64` or **Intel Chip** for `x86_64`), open it from Applications, and wait until Docker reports **Engine running**.
   - Copy the git-ignored local environment template (safe — `.env` is ignored by git and `.env.example` already configures local test Postgres on port `5433` and `DEV_SEED_PASSWORD=DevPassword123!`):
     ```bash
     cp .env.example .env
     ```
   - Start PostgreSQL, apply migrations once, and run `WebApi` + Vite in two Terminal tabs:
     ```bash
     docker compose up -d                                            # Local Postgres 17 on port 5433
     dotnet run --project src/StockEmailSystem.WebApi -- --migrate-only
     dotnet run --project src/StockEmailSystem.WebApi                # Tab 1: http://localhost:5200 (/swagger)
     cd frontend && npm run dev                                      # Tab 2: http://localhost:5173 (/api -> :5200)
     ```
   - Open **`http://localhost:5173`**. To test logged-in screens, sign in with the auto-seeded dev account: **`Tyler`** (or `tyler.s.kelly1010@gmail.com`) / **`DevPassword123!`**.
5. **Optional — GitHub CLI (`gh`) for PRs:** Install via `brew install gh` and run `gh auth login` (follow browser prompt) so Claude Code can open Pull Requests cleanly after Will approves.

> **macOS Pitfalls for Claude Code to Watch For:** Modern macOS uses **`zsh` (`~/.zshrc`)**, not `~/.bash_profile`; always match `arm64` vs. `x86_64` installers to `uname -m`; and remind Will that local ports (`5173`, `5200`, `5100`, `5433`) intentionally avoid macOS AirPlay Receiver on port `5000`.

---

## 8. Daily Local Verification Commands

```bash
# Frontend (Vue 3 + Vuetify 3 + TypeScript)
cd frontend && npm run type-check && npm run test:unit && npm run build

# Backend (.NET 10 — matches GitHub Actions verify)
dotnet restore StockEmailSystem.slnx
dotnet build StockEmailSystem.slnx --configuration Release --no-restore
dotnet test tests/StockEmailSystem.UnitTests --configuration Release --no-build

# Real-PostgreSQL 17 Integration Tests (requires Docker Desktop running)
dotnet test tests/StockEmailSystem.IntegrationTests --configuration Release --no-build

# Optional: full local V3 multi-container stack (FE :8080, ControlPlane 127.0.0.1:5100, Webhook :8090)
docker compose -f docker-compose.v3.yml up --build --scale job-worker=2
```

> **Cloud Sandbox Note (e.g., Claude Code Web):** If Docker is unavailable, run all non-Docker checks (`npm` checks, `dotnet build`, `UnitTests`) and state in the PR that `IntegrationTests` will run in GitHub Actions `verify`.

---

## 9. Worked Examples

- **Green-Zone Example (UI Copy & Contrast):** Will asks to update the welcome headline and brighten button contrast. Claude Code reads `HeroView.vue`, `main.scss`, and `vuetify.ts`, explains in plain English that `HeroView.vue` is the home storefront and `main.scss` is the master color sheet that overrides defaults, asks Will to confirm a 3-step plan, edits on `will/update-hero-copy`, runs `type-check`, `test:unit`, and `build`, summarizes the visible changes plainly, and opens a PR to `main` assigned to Tyler.
- **Red-Zone Example (Architectural / AWS Boundary):** Will asks to add Redis caching and move Amazon email sending into `WebApi`. Claude Code stops immediately without editing any files, explains in plain English that PostgreSQL handles caching and Amazon email credentials are deliberately locked inside the hidden `ControlPlane` box for security, confirms no files were changed, and gives Will a short message to send Tyler.

---

## 10. Authoritative Repository Documentation (Progressive Disclosure)

Load deeper docs on demand when a task enters a specific subsystem:

| File | Covers | Freshness Note |
| :--- | :--- | :--- |
| [AGENTS.md](./AGENTS.md) & [.agents/rules/domain-memory.md](./.agents/rules/domain-memory.md) | Live V3 guardrails, contracts, and invariants. | **Authoritative V3.** |
| [.agents/rules/dotnet-standards.md](./.agents/rules/dotnet-standards.md) | C#, EF Core, Hangfire, Dual CSRF, caching, and tests. | **Authoritative V3.** |
| [architecture.md](./architecture.md) | Full architecture guide. | **Use §8 (V3 Implemented).** §§1–6 are retired V2 history. |
| [frontend_architecture.md](./frontend_architecture.md) | Vue 3/Vuetify 3 SPA, Nginx, cookies/CSRF, `APIResponse<T>`, Pinia. | **Authoritative** (`GET /api/history` is now implemented). |
| [theme.md](./theme.md) | Material 3 tokens & WCAG contrast audit. | Original `#7D5260` mock baseline; check live `main.scss` first. |
| [diagrams/StockMailSystemV3.drawio](./diagrams/StockMailSystemV3.drawio) | Visual V3 architecture source of truth. | **Authoritative V3.** |
| [Standards.md](./Standards.md) & [FurtureWork.md](./FurtureWork.md) | DI/appsettings rules, `net11.0` future target, V3 completion log. | Current build targets `net10.0` in `Directory.Build.props`. |
| [deploy/ec2/docker-compose.single.yml](./deploy/ec2/docker-compose.single.yml) & [deploy/ec2/deploy-single.sh](./deploy/ec2/deploy-single.sh) | Live AWS single-EC2 (`t4g.small`) stack & deploy script. | **Live AWS truth** (read-only unless Tyler assigns ops work). |
| [.github/workflows/build-and-push.yml](./.github/workflows/build-and-push.yml) & [.github/workflows/deploy-ec2.yml](./.github/workflows/deploy-ec2.yml) | CI verification, multi-arch GHCR builds, manual EC2 deploy. | **Live CI/CD truth** (read-only unless Tyler assigns ops work). |

When in doubt about safety or architecture, **stop and ask Tyler** (or leave a question on the PR for Tyler to review)!
