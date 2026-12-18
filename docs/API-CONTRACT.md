# API Contract and Compatibility Matrix

## Contract policy

This file is the source of truth for endpoints used by native screens. A route is not considered implementation-ready merely because it appears in upstream documentation or in a local smoke-test script. It must be checked against an exact supported Go server version and covered by a test.

Do not use direct SQLite reads or writes as a substitute for an API endpoint.

## Pinned server baseline

The upstream GitHub latest-stable release endpoint was checked on 2026-12-18 and returned v4.37.0, published 2026-12-17. The source audit in this document is pinned to tag v4.37.0.

- Release: https://github.com/zexadev/gemini-web2api-go/releases/tag/v4.37.0
- Source: https://github.com/zexadev/gemini-web2api-go/tree/v4.37.0
- Windows x64 asset: gemini-web2api-go_v4.37.0_windows_amd64.exe
- Windows x64 SHA-256 from release metadata: 427f076aaf0c6e87b291b5c06065299d3355b40abac68fa66be73502fc947cdb

The release's SHA256SUMS.txt should also be downloaded and checked by the updater; the release metadata digest is a pinned cross-check, not a replacement for validating the downloaded manifest and asset.

## Known local defaults

| Setting | Current known value | Evidence status |
|---|---|---|
| Base URL | http://127.0.0.1:8083 | User's current launcher/test setup |
| API base URL | http://127.0.0.1:8083/v1 | User's current launcher/test setup |
| Web Admin | http://127.0.0.1:8083/admin | User's current launcher/test setup |
| Database | %LOCALAPPDATA%/GeminiWeb2API/data/gemini.db | User's current installation |
| Configuration | %LOCALAPPDATA%/GeminiWeb2API/config.json | User's current installation |
| Initial pinned server version | v4.37.0 | User-reported version; also confirmed as the latest stable on 2026-12-18 |

## Process launch and readiness

Source-verified and partially runtime-verified against tag v4.37.0:

- The executable supports --config, --port, --cookie-file, --proxy, --impersonate, --db, --admin-token, --api-key, and --version.
- There is no --host flag in this tag; the listen host is read from config.json. Do not change the user's existing host setting implicitly.
- Config loading reads the explicit --config path when supplied. Otherwise it searches ./config.json and then $HOME/.config/gemini-web2api/config.json.
- ADMIN_TOKEN environment variable is used only when the loaded config has an empty admin_token. A non-empty configured token wins.
- The server binds with net.Listen before printing its startup banner. The Listening line is emitted only after the port is bound and can be used as a readiness hint.
- GET / returns JSON with status = "ok", version, and models.
- Runtime contract tests launch an isolated temporary instance with an explicit --config path, a random loopback port, a temp database, a generated admin token in the temp config, and a generated API key supplied through the child's API_KEY environment variable (never on the command line). Startup reaches a healthy GET / reporting version 4.37.0.

The desktop process manager should pass the explicit config path and set the working directory to the existing installation root. It must not add secret-bearing command-line arguments.

## Endpoint inventory

| Area | Method and path | Intended use | Evidence status |
|---|---|---|---|
| Health | GET / | Reachability and server identity | Runtime verified in v4.37.0: 200 JSON with status = "ok", version = "4.37.0", and models |
| Models | GET /v1/models | Model discovery | Runtime verified in v4.37.0: bearer-authenticated 200 list payload; missing/invalid key returns 401 invalid_api_key; unauthenticated probe returns 401 when protection is enabled |
| Chat completions | POST /v1/chat/completions | Explicit live generation test | Runtime verified for auth and validation errors only: invalid key 401, invalid request (for example unknown model) 400. Successful generation is source-verified only and is never run automatically because it may consume upstream quota |
| Admin config | GET /admin/api/config | Admin authentication check | Runtime verified in v4.37.0: bearer-authenticated 200 with deploy.admin_auth boolean; missing/wrong bearer returns 401 {"error":"unauthorized"} |
| Admin stats | GET /admin/api/stats | Native dashboard summary | Runtime verified in v4.37.0 behind bearer auth: 200 with window_hours, total_requests, success, failures, success_rate, avg_ms, prompt_tokens, output_tokens, and collection fields error_breakdown, by_model, by_proxy (may be null when empty) |
| Admin logs | GET /admin/api/logs | Native log viewer | Runtime verified in v4.37.0 behind bearer auth: GET ?tail=N returns 200 {total, items[{id, ts, time, level, source, message, raw}]}; DELETE is not used by the desktop app |
| Admin login | POST /admin/api/login | Admin session creation | Source verified: JSON token body; returns HttpOnly session cookie. Not exercised by desktop diagnostics; runtime contract test intentionally does not create sessions |
| Web Admin | /admin | Advanced administration | Route registered in v4.37.0; embedded-view compatibility remains unverified |

The desktop Admin adapter also never calls GET /admin/api/apikey (live key disclosure) or DELETE /admin/api/logs, never reads/writes SQLite directly, and never accepts or stores cookies.

Upstream documentation:
- [Go server README](https://github.com/zexadev/gemini-web2api-go)
- [Example server configuration](https://github.com/zexadev/gemini-web2api-go/blob/v4.37.0/config.example.json)

The Web Admin remains authoritative for advanced Cookie Pool, Proxy Pool, and settings operations. Do not reproduce these internals with direct DB access.

## Authentication boundaries

Source-verified and runtime-verified for v4.37.0:
- Admin API protected routes accept Authorization: Bearer <admin-token> or a valid admin session cookie. Runtime contract tests confirm a valid bearer token is accepted and a missing/wrong bearer token returns 401. The desktop application uses only Authorization: Bearer <admin-token>; it does not create login sessions, accepts no cookies, and does not call /admin/api/login.
- POST /admin/api/login accepts a JSON token and returns the gemini_admin_session cookie. This route is deliberately not used for diagnostics because it creates persistent session rows in the server database.
- The upstream source also accepts ?token= for admin authorization. The desktop application must not use query-string credentials because URLs can leak through history and logs.
- OpenAI-compatible routes are wrapped in the API-key middleware. Runtime contract tests confirm Authorization: Bearer <api-key> is accepted, and a missing or invalid key returns 401 with {"error":{"message":"...","type":"invalid_request_error","code":"invalid_api_key"}}. Upstream source accepts x-api-key, x-goog-api-key, and ?key= as fallbacks; the desktop client uses only Authorization: Bearer <api-key> and never uses header or query-key alternatives.
- The desktop API-key check uses one authenticated GET /v1/models request, then probes GET /v1/models without authentication. A 401 proves API-key protection is enabled; a 200 warns that protection is disabled and the supplied key was not verified. It does not issue a duplicate authenticated model request.
- The desktop Admin authentication check calls GET /admin/api/config with the bearer token. A 200 with deploy.admin_auth = true verifies the token; deploy.admin_auth = false returns a warning that the token was not verified; 401 maps to invalid credentials; 404 maps to Admin API unavailable.
- Read-only diagnostics stop before any admin, API-key, or model request when the server state is Stopped or PortConflict. Live generation requires explicit user confirmation that upstream quota may be consumed, a reachable server, a supported verified version, and an API key. It posts a non-streaming request with stream = false and is never called by read-only diagnostics.

Credentials must not be included in URLs, log messages, exception text, or user-visible diagnostics. Error detail, stats samples, and log messages returned by the server are redacted and bounded before being exposed.

## Shutdown capability

Source-verified for v4.37.0:
- No /admin/api/shutdown route is registered.
- The app startup path calls http.Server.Serve and does not register an http.Server.Shutdown or signal-driven graceful-stop path.
- Do not assume a graceful shutdown endpoint or signal exists. The desktop app's force-stop fallback must be explicit, ownership-safe, and warn that in-flight requests can be interrupted.

## Configuration precedence

The startup code loads config, then applies supported command-line overrides. ADMIN_TOKEN is applied only if config.admin_token is empty. Runtime settings persisted by the server may take precedence for their own settings; deployment-level host/port/database/token handling must remain separate. The desktop app must model those categories explicitly.

## Version compatibility

| Go server version | Process launch | Health | Admin API | OpenAI API | Updates |
|---|---|---|---|---|---|
| v4.37.0 | Source verified; isolated temp launch passed runtime contract tests | Runtime verified: GET / healthy with version 4.37.0 | Config auth check, stats, and logs runtime verified with bearer auth; login/session intentionally not exercised | Models, API-key verification, and chat auth/validation errors runtime verified; successful live generation requires explicit confirmation and was not run automatically | Latest release metadata and Windows x64 asset digest captured; updater tests pending |

## Runtime contract tests and representative shapes

Contract tests live in `tests/GeminiWeb2API.UnitTests/Contract/` and are skipped by default. Set `GEMINI_WEB2API_CONTRACT_BINARY` to the local pinned Windows binary path to run them:

```powershell
$env:GEMINI_WEB2API_CONTRACT_BINARY = "C:\path\to\gemini-web2api-go.exe"
dotnet test tests/GeminiWeb2API.UnitTests/GeminiWeb2API.UnitTests.csproj --configuration Release --filter "Category=Contract"
```

Safety properties of the contract suite:
- It verifies the binary SHA-256 equals the pinned v4.37.0 digest before launching anything.
- It launches only an isolated temp instance on a random loopback port with a temp config and temp SQLite database, generated ephemeral credentials, and no Gemini login cookies or proxies.
- It kills only the child process it started and removes its temp directory afterward; it never stops or probes the user's existing server.
- It does not call `/admin/api/login`, `/admin/api/apikey`, `DELETE /admin/api/logs`, or a successful chat completion. Chat coverage is limited to rejected authentication (401) and request validation (400) before any upstream generation.

Representative runtime-verified shapes (with secrets removed):
- `GET /` -> 200 `{"status":"ok","version":"4.37.0","models":[...]}`
- `GET /v1/models` with valid bearer -> 200 `{"object":"list","data":[{"id":"...","object":"model","created":1700000000,"owned_by":"google","description":"..."}]}`; the desktop client sorts models by `id`
- Invalid/missing API key -> 401 `{"error":{"message":"...","type":"invalid_request_error","code":"invalid_api_key"}}`
- Invalid chat request (for example unknown model) -> 400 `{"error":{"message":"..."}}`
- Admin auth failure -> 401 `{"error":"unauthorized"}`
- `GET /admin/api/config` with valid bearer -> 200 including `deploy.admin_auth` boolean
- `GET /admin/api/stats?hours=N` -> 200 with the stats fields listed above; empty collections may serialize as `null` and are mapped to empty lists
- `GET /admin/api/logs?tail=N` -> 200 `{"total":N,"items":[{"id":...,"ts":"...","time":"...","level":"...","source":"...","message":"...","raw":"..."}]}`

## Change procedure

When a new server version is supported:

1. Record the exact tag and binary checksum.
2. Compare relevant upstream source/API behavior.
3. Run local contract tests against the binary.
4. Update this matrix and capability detection.
5. Keep fallback behavior for previously supported versions where feasible.
