# Architecture

## Purpose and scope

Gemini Web2API Desktop is a Windows-first native control application for the existing gemini-web2api-go server. The Go executable remains the backend and remains independently operable. The desktop application is a companion process, not a server rewrite.

The design uses MVVM at the presentation layer and Clean Architecture boundaries underneath it.

## High-level topology

~~~mermaid
flowchart TD
    UI["Avalonia UI / MVVM"] --> APP["Application services and use cases"]
    APP --> DOMAIN["Domain"]
    APP --> INFRA["Infrastructure ports / adapters"]
    INFRA --> PROC["Go process manager"]
    INFRA --> ADMIN["Admin API client"]
    INFRA --> API["OpenAI-compatible API client"]
    INFRA --> UPDATES["Release and update manager"]
    PROC --> GO["Existing Go server executable"]
    ADMIN --> GO
    API --> GO
    GO --> DB["Server-owned SQLite database"]
    UI --> WEB["Upstream Web Admin (embedded when supported)"]
    WEB --> GO
~~~

## Projects and responsibilities

| Project | Owns | Must not own |
|---|---|---|
| GeminiWeb2API.Desktop | Avalonia views, ViewModels, app composition root, navigation, tray integration | HTTP endpoint rules, process ownership policy, release parsing |
| GeminiWeb2API.Application | Use-case orchestration, interfaces/ports, application-facing models | Avalonia, Windows APIs, concrete HTTP/process/file implementations |
| GeminiWeb2API.Domain | Server states, endpoint value objects, domain invariants | UI, HTTP, filesystem, dependency injection |
| GeminiWeb2API.Infrastructure | Go process adapter, HTTP clients, release/download logic, Windows security, desktop preference persistence | UI presentation and business policy |
| GeminiWeb2API.UnitTests | Fast unit tests for domain, application, and infrastructure rules, plus opt-in runtime contract tests | Automatic real Gemini calls or ordinary tests that require machine-specific binaries; contract tests skip unless the pinned binary path is explicitly supplied via GEMINI_WEB2API_CONTRACT_BINARY |

Allowed dependency direction:

- Desktop -> Application + Infrastructure.
- Infrastructure -> Application + Domain.
- Application -> Domain.
- Domain -> no project references.

The Desktop project is the composition root. Infrastructure implements Application contracts. ViewModels must call Application abstractions rather than issuing HTTP requests or manipulating processes directly.

## Core runtime boundaries

### Server process lifecycle

The Process Manager will distinguish a server launched and owned by this app from a server that was already running. The latter is represented as ExternalRunning: it may be inspected and used, but the desktop app must not stop it.

A process handle alone is not a durable ownership identity across restarts. The initial process manager now persists PID, canonical executable path, and process start time under the desktop subdirectory and revalidates all three before a force-stop. It refuses to start when the endpoint is not positively classified as stopped, and refuses to stop an external/unverifiable process. The manager's stop operation is explicitly named ForceStopOwnedProcessAsync because v4.37.0 has no graceful shutdown contract. Startup readiness now requires the source-verified `Listening:` stdout banner (emitted after net.Listen succeeds) plus a healthy GET `/` response, preventing a race where another compatible server binds the port while the child fails to start. Both stdout and stderr are drained to prevent redirected-pipe blocking; raw output is not persisted. Native Server Process Control is now wired into the dashboard: executable/config file pickers, saved non-secret path preferences, Start, and a modal Force Stop confirmation. The Start action delegates to the ownership-aware manager; Force Stop is disabled unless the process manager reports a verified owned PID. Runtime launch/stop tests and ongoing child-exit monitoring remain pending. The native tray now provides Open Dashboard, Refresh Server Status, Open Web Admin, and Quit; closing the main window hides it to the tray. A named Windows mutex prevents multiple desktop controller instances. Quit explicitly confirms the server will remain running (or external servers remain untouched); it never silently stops the Go process. Never kill by port or process name.

#### Verified v4.37.0 behavior

The pinned upstream tag was checked against the official repository source on 2026-12-18. Its startup path:
- accepts an explicit --config path and supports --port, --db, --admin-token, --api-key, --cookie-file, --proxy, --impersonate, and --version;
- calls net.Listen before printing the Listening banner, so that banner is a useful child-process readiness signal;
- exposes GET / with JSON status, version, and model names;
- runs the HTTP server via http.Server.Serve.

The v4.37.0 startup path does not register an HTTP shutdown endpoint or call http.Server.Shutdown / a signal-aware shutdown path. Do not describe Ctrl+C or Process.Kill as graceful shutdown. A force-stop fallback must be visibly identified as such, require explicit confirmation because active requests can be interrupted, be bounded, and target only a process the app positively owns. If the server is external, the desktop app must never stop it.

Runtime contract tests now confirm an isolated v4.37.0 instance launches with an explicit temp config, reaches healthy GET / with version 4.37.0, and matches the verified read-only Admin/OpenAI auth and payload shapes documented in API-CONTRACT.md. The source-level shutdown finding remains unchanged and no graceful-stop capability is claimed.

### API clients and diagnostics

Admin API and OpenAI-compatible API clients are separate adapters because they have different authentication and operational consequences. The API contract is versioned in API-CONTRACT.md; every endpoint used by native screens must be tested against the pinned server release.

- `ServerContractCatalog` marks only server version `4.37.0` (normalizing a leading `v`) as verified; any other version is reported as unverified with no capability claims.
- `AdminApiClient` is a read-only adapter using only `Authorization: Bearer <admin-token>`. It performs the admin authentication check through `GET /admin/api/config` (`deploy.admin_auth`), reads typed stats from `GET /admin/api/stats?hours=N`, and reads typed logs from `GET /admin/api/logs?tail=N`, redacting secrets and error samples. It never creates a login session, accepts cookies, reads the live key endpoint, deletes logs, or touches SQLite.
- `OpenAiApiClient` uses only `Authorization: Bearer <api-key>` and never query-string keys, cookies, or alternative key headers. It performs model discovery via `GET /v1/models` (sorted by id), verifies API-key protection by reusing the authenticated models result and probing the route without auth, and performs explicit non-streaming `POST /v1/chat/completions` requests with typed error mapping, redaction, and separate read-only/live timeouts.
- `ConnectionDiagnosticsService` keeps health, admin authentication, API-key authentication, model discovery, and live generation as separate operations. Read-only diagnostics short-circuit all auth/model checks when the server is stopped or the port is conflicted and never call chat completions. Live generation requires explicit confirmation that upstream quota may be consumed, valid model/prompt input, an API key, a reachable server, and verified v4.37.0 capability detection before any request is sent.
- Infrastructure registers dedicated API HTTP clients with cookies, automatic redirects, and proxies disabled. ViewModels remain barred from issuing HTTP requests directly; native diagnostics/models UI, credential entry, and the visible live-generation confirmation UI are deferred to Issue #6.
- `SecretValue` / `ServerCredentials` keep credentials in memory and redact them from string representations; this increment does not persist secrets or add DPAPI storage.

### Hybrid administration

Native screens cover frequently used status and diagnostics workflows. Advanced server operations remain owned by the upstream Web Admin. An embedded browser view is optional and will be used only after validating Avalonia WebView support, platform behavior, and packaging. Opening the admin page in the system browser remains the fallback.

The desktop app must not reimplement upstream Cookie Pool, Proxy Pool, or settings internals merely to duplicate the Web Admin.

### Managed updates

Go-server update flow:

1. Discover the latest stable compatible release.
2. Select an asset for the current OS and architecture.
3. Download the asset and checksum manifest.
4. Verify SHA-256 before staging.
5. Ask for explicit approval before stopping/switching the server.
6. Stage binaries side-by-side; do not overwrite a running executable.
7. Preserve config, database, and secrets.
8. Start the new binary and verify health.
9. Roll back to the previous known-good binary if the health check fails.

The desktop application's own update mechanism is a separate lifecycle and must not be conflated with server updates.

## Configuration boundaries

The existing server setup is known to use:

- %LOCALAPPDATA%/GeminiWeb2API/config.json
- %LOCALAPPDATA%/GeminiWeb2API/data/gemini.db
- %LOCALAPPDATA%/GeminiWeb2API/secrets/admin-token.txt
- %LOCALAPPDATA%/GeminiWeb2API/secrets/api-key.txt
- Default loopback endpoint http://127.0.0.1:8083

These paths and defaults come from the current user setup and must be treated as a discovery starting point, not as universal hard-coded paths. The desktop app must preserve existing locations and values.

Desktop path preferences are stored separately in `%LOCALAPPDATA%/GeminiWeb2API/desktop/settings.json`; this file contains only the selected executable and config paths, never tokens or cookies. Upstream runtime settings stored in the database may take precedence over values in config.json; deployment settings such as the listening port, database path, and admin token require separate handling. The desktop app must use supported APIs for runtime configuration and must not write to the server-owned database.

For an existing installation, launch with an explicit --config path and use the installation root as the working directory. Do not pass admin/API tokens as command-line arguments. Preserve the configured host: the upstream default is 0.0.0.0, while this installation uses 127.0.0.1.

## Decision log

- Avalonia: selected for a native .NET desktop experience while keeping UI code in C#.
- Hybrid admin: native daily operations; upstream Web Admin for advanced operations.
- Manual startup: desktop app is launched by the user and does not register itself to launch with Windows.
- Managed server updates: updates are discovered and prepared automatically but require user approval before applying.
- Existing Go backend: preserve upstream binary and data model; do not fork or rewrite it.
- Central package management: package versions are pinned in one repository file.
- Version-aware API adapter: do not assume one server release's routes and payloads are stable forever.
