# StockEmailSystem — Frontend & User-Facing Web App Architecture

**Design & Visual Sources:**
- User Flow Diagram: [UI_Mocks/FEWebAppFlow.drawio](./UI_Mocks/FEWebAppFlow.drawio)
- Services & Preview Mock: [UI_Mocks/UpdateServices.png](./UI_Mocks/UpdateServices.png) · [UI_Mocks/UpdateServices.fig](./UI_Mocks/UpdateServices.fig)
- Material 3 Color Scheme & Tokens: [theme.md](./theme.md)
- Backend System Architecture: [architecture.md](./architecture.md) · [FurtureWork.md](./FurtureWork.md)

---

## 1. Overview & Core Technology Stack

The **StockEmailSystem Frontend** is a **stateless Single Page Application (SPA)** that allows subscribers to register, authenticate, manage their account, configure daily 30-minute ET digest jobs (`users_jobs`, services, legal data sources), preview digest layouts in real time, and (future) inspect email delivery history.

| Layer | Technology / Choice | Rules & Constraints |
| :--- | :--- | :--- |
| **Framework** | **Vue 3** + **Vuetify 3** | Use Vuetify components and utility classes (`pa-*`, `d-flex`, etc.); avoid heavy per-component CSS |
| **Language** | **TypeScript** (strict) | Prefer TypeScript everywhere over JavaScript |
| **State Management** | **Pinia** (in-memory only) | **No `localStorage` / `sessionStorage` persistence**; reload wipes client state and rehydrates from DB |
| **Build & Dev Proxy** | **Vite** + `vite-plugin-vuetify` | Vite reverse proxy forwards `/api/*` locally to preserve same-origin semantics |
| **Styling** | **Vuetify Theme** + **Global SCSS** | Vuetify owns color tokens; global SCSS owns custom component modifiers and wins on conflicts |
| **Auth & Security** | **ASP.NET Core Identity** (`HttpOnly` Sliding Cookies) | Dual CSRF defense (`X-CSRF: 1` / `X-Requested-With` + Antiforgery `XSRF-TOKEN` cookie) |

---

## 2. Deployment Topology & Network Isolation

### 2.1 Production Container Topology
In production, the frontend and user-facing backend share a single server instance inside **separate containers** fronted by an **Nginx reverse proxy**. The heavy background processing pipeline (**Main System Service**: Hangfire, Apify webhooks, `DataService`, `DataBuilder`, `EmailFactory` / Amazon SES) remains completely isolated from Nginx and web ingress; **PostgreSQL** is the sole shared point of contact.

```mermaid
flowchart LR
    Browser["User Browser<br/>(Vue 3 SPA + HttpOnly Auth Cookie)"]

    subgraph Server["Web / App Server Instance"]
        Nginx["Nginx Reverse Proxy<br/>(Public Ingress, Same-Origin)"]
        FE["FE Container<br/>(Static Vue/Vuetify Bundle<br/>SPA try_files fallback)"]
        BEWeb["BE Web Container<br/>(UserConfigService + JobFactory<br/>ASP.NET Core Identity + /api/*)"]

        Nginx -- "/ (SPA routes & static assets)" --> FE
        Nginx -- "/api/* (same-origin proxy)" --> BEWeb
    end

    subgraph Data["Shared Persistence"]
        Postgres[("PostgreSQL DB<br/>• Identity + Data Protection Keys<br/>• Public Web Catalog Tables<br/>• users_jobs, selections, cache, queue")]
    end

    subgraph Isolated["Isolated Backend Pipeline (No Public Web Proxy)"]
        MainSystem["Main System Service<br/>(Hangfire Scheduler, Webhooks,<br/>DataService, DataBuilder, EmailFactory/SES)"]
    end

    BEWeb <--> Postgres
    MainSystem <--> Postgres
```

### 2.2 Routing & Origin Rules
1. **Strict `/api/*` Backend Prefix**: Every backend endpoint exposed by `UserConfigService` / `JobFactory` lives under `/api/*`.
   - Nginx serves SPA history-mode fallback (`try_files $uri $uri/ /index.html`) **only** for non-`/api/` paths so unknown `/api/*` requests return JSON `404` rather than `index.html`.
2. **Same-Origin Everywhere (No Prod Cross-Origin Consumers)**:
   - **Production**: Nginx serves both `/` and `/api/*` on the same origin. There are no cross-origin web consumers in production.
   - **Local Development**: Vite runs a reverse proxy forwarding `/api/*` to the local `.NET` backend so development mirrors production same-origin behavior without disabling CORS protections.
3. **Multi-Instance Horizontal Scaling**:
   - Scaling the `UserConfigService + JobFactory` BE container to multiple replicas behind Nginx is supported by persisting **ASP.NET Core Data Protection keys** in **PostgreSQL** (`Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`), ensuring `HttpOnly` auth and antiforgery cookies decrypt consistently across instances.

---

## 3. Authentication, Session Lifecycle & CSRF Protection

### 3.1 ASP.NET Core Identity Sliding Cookies
- Authentication uses **ASP.NET Core Identity with EF Core** and `[Authorize]` attributes on protected `/api/*` endpoints.
- Sessions use **`HttpOnly` sliding-expiration cookies** (unreadable by JavaScript). There are no JWTs in `localStorage` and no separate refresh-token flow.
- **Cookie Security Policy**:
  - **Production**: `CookieSecurePolicy.Always`, `HttpOnly = true`, `SameSite = Lax` (or `Strict`).
  - **Local Development**: `CookieSecurePolicy.SameAsRequest` so `http://localhost` behind Vite's dev proxy does not silently drop auth/antiforgery cookies.

### 3.2 Dual CSRF Protection (Required on All `POST`, `PUT`, `DELETE`)
Because browsers automatically attach `HttpOnly` cookies on requests, every state-changing endpoint (`POST`, `PUT`, `DELETE`) enforces **both**:
1. **Custom Header Requirement**: Require `X-CSRF: 1` (or `X-Requested-With: XMLHttpRequest`). Browsers block cross-origin custom headers without a CORS preflight (`OPTIONS`) approval, which the backend rejects for untrusted origins.
2. **ASP.NET Core Antiforgery Token (`IAntiforgery`)**: Backend issues a JS-readable `XSRF-TOKEN` cookie (`HttpOnly = false`); the FE HTTP client reads `XSRF-TOKEN` and sends it in the `X-XSRF-TOKEN` request header.
3. **Token Rotation on Auth Transitions**: Because ASP.NET Core binds antiforgery tokens to the authenticated principal, `/api/auth/login`, `/api/auth/register`, and `/api/auth/logout` **must re-issue a fresh `XSRF-TOKEN` cookie**, backed by a `GET /api/auth/csrf` fallback endpoint.

### 3.3 Boot Hydration & Route Guard Contract
Because Pinia holds zero `localStorage` state, refreshing the browser wipes client memory while the `HttpOnly` cookie remains intact.

1. **Startup Gate (`GET /api/auth/me`)**: Before resolving any protected route, the router awaits an initial auth hydration check (`authStore.initAuth()`):
   - **`200 OK`**: Hydrate Pinia user session and continue to the requested route.
   - **`401 Unauthorized`**: User is unauthenticated; redirect to `/login` (unless navigating to a public route).
   - **`500` or `type: 0` (Network/DB failure)**: Route to **`/500`** (*never* falsely kick the user to `/login`).
2. **Guard Bypass Routes**: Public and error routes (`/`, `/login`, `/signup`, `/401`, `/500`) **bypass** the `auth/me` redirect guard to prevent infinite error loops.
3. **`/500` Recovery**: The `/500` screen exposes an explicit **Retry** button that resets auth-check state and re-runs `GET /api/auth/me`.

---

## 4. Strict Service Layer & `APIResponse<T>` Contract

### 4.1 Architectural Rules
- All API communication lives in **strict, consumer-independent TypeScript service modules** (e.g., `authService`, `catalogService`, `digestConfigService`, `accountService`, `emailHistoryService`).
- Services must **never** import Vue components, `vue-router`, or Pinia stores.
- **Transport Wrapper Responsibilities**:
  - Sends `credentials: 'include'` (for `HttpOnly` cookies).
  - Injects `X-CSRF: 1` and reads `XSRF-TOKEN` $\rightarrow$ `X-XSRF-TOKEN` on `POST`, `PUT`, `DELETE`.
  - Does **not** swallow or globally redirect on `401` or `500`—all HTTP and network errors are caught inside the service layer and converted into `APIResponse<T>`.

### 4.2 `APIResponse<T>` Type Contract
The service layer always returns a **discriminated union** so TypeScript narrows `data` and `errorMessage` safely without non-null assertions:

```ts
export type APIResponse<T = void> =
  | (T extends void ? { success: true } : { success: true; data: T })
  | { success: false; errorMessage: string; type: number };
```

- **`type`**:
  - HTTP status code (`400`, `401`, `403`, `404`, `409`, `500`, etc.) when an HTTP response was received.
  - **`0`** when a client-side network drop, DNS failure, or request timeout occurred.
- **Sanitized Error Mapping**:
  - Services never expose raw backend paths, stack traces, or internal exception strings (e.g., `403 User not authorized for /api/...` $\rightarrow$ `"User is not Authorized"`).
  - Each service maps endpoint-specific status codes to safe, contextual messages (e.g., `authService.registerEmail` maps `409` $\rightarrow$ `"Email already registered"`).
  - **Consumer Override**: Parent stores/components may display `res.errorMessage` directly, inspect `res.type` to substitute a custom message, or route to `/401` or `/500`.

---

## 5. Public Catalog Extensions, User Flows & State Behavior

### 5.1 Web-Only Public Catalog Tables (Planned BE Refactor)
To support the UI without exposing internal pipeline tables directly, the backend will add **public web-app metadata tables** linked via foreign keys to the internal `services` and `datasources` tables:

| Public Table / Resource | Purpose & Fields |
| :--- | :--- |
| **Public Services Table** | Linked by FK to internal `services`; stores display name, user-facing description, sort order, and **`isActive`** flag (retired services stay readable so existing saved jobs render gracefully for removal). |
| **Public Data Sources Table** | Linked by FK to internal `datasources`; stores web-safe names/descriptions without internal `costPerRequest` fields. |
| **Compatibility Map** | Maps each public service to its legal data sources (`service` $\leftrightarrow$ `dataSources`). |

- **Fetching Strategy**: The catalog service fetches `services`, `datasources`, and the `compatibilityMap` as **separate API calls** rather than one bundled payload.

### 5.2 Screen Flow & Digest Configuration (`FEWebAppFlow.drawio`)
```mermaid
flowchart LR
    Hero["Welcome / About<br/>(Hero Screen)"] --> Login["Login"]
    Login <--> SignUp["Sign up"]
    Login --> Dashboard["Account Dashboard"]

    Dashboard <--> AccountMgr["Account Manager<br/>(Email / Subscription Plan)"]
    Dashboard <--> History["Email History / Stats<br/>(Service Layer Stubbed)"]
    Dashboard <--> Digest["Configure Daily Digest<br/>(In-View Panel Flow)"]

    Digest <--> TimeSlot["Time Slot Manager<br/>(ET 30-min Slots)"]
    Digest <--> SelectServices["Select Services<br/>(Autocomplete + Chips)"]
    SelectServices <--> SelectSources["Select Data Sources<br/>(Filtered by Compatibility Map)"]
    SelectSources <--> Confirm["Confirm<br/>(Atomic Batch Save)"]
    Confirm --> Digest
```

### 5.3 Pinia Drafts, Batch `Confirm`, Optimistic UI & Real-Time Preview
1. **Batch `Confirm` (`Configure Daily Digest`)**:
   - `Select Services` $\rightarrow$ `Select Data Sources` edits an **in-memory Pinia draft** alongside the real-time preview and commits atomically to PostgreSQL when the user clicks **`Confirm`**.
   - **Unsaved Changes Guard**: Leaving the digest editor (`Account Manager`, `Email History`, route change) with uncommitted draft changes prompts the user to confirm discarding; if they leave, the Pinia draft is discarded.
2. **Optimistic UI (Immediate Actions Only)**:
   - Actions expected to persist immediately upon interaction (e.g., drag-and-drop ordering or instant toggle saves) update UI optimistically and **roll back + notify the user** if the underlying API call fails.
   - Standard form field edits are **never** rolled back on save errors.
3. **Real-Time `Email Preview`**:
   - Renders client-side using the selected service titles and **hardcoded dummy digest text**, updating instantaneously as chips are added/removed without invoking `DataService`, external data clients, or DeepSeek.
4. **Email History / Stats**:
   - Placeholder screen with an **empty/stubbed service layer** until `public.emailQueue` ([FurtureWork.md](./FurtureWork.md)) is implemented.

---

## 6. Styling Architecture (Vuetify Theme + Global SCSS)

Full color palettes, M3 Baseline references, and WCAG 2.1 contrast rules are documented in [theme.md](./theme.md).

1. **Responsibility Split**:
   - **Vuetify `ThemeDefinition`**: Owns runtime color roles (`primary: #7D5260`, `primaryContainer: #FFD8E4`, `onPrimaryContainer: #31111D`, `surfaceContainerHighest: #E6E0E9`, `outlineVariant: #CAC4D0`, Light/Dark schemes).
   - **Global SCSS (`src/styles/settings.scss` + `src/styles/main.scss`)**:
     - `settings.scss` configures compile-time Vuetify SASS variables via `vite-plugin-vuetify`.
     - `main.scss` is imported **after** Vuetify in `main.ts` and defines shared component modifiers that transform Vuetify components globally (e.g., `.v-card.ses-glass-card` for the frosted `Email Preview` card, `.v-data-table.ses-table` for custom tables).
   - **Precedence Rule**: Whenever Vuetify defaults and global SCSS conflict, **global SCSS always takes dominance**.
   - **Component Rule**: Prefer inline Vuetify utility classes inside `.vue` templates; avoid heavy component-scoped `<style>` blocks.
