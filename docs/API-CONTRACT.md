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

Source-verified against tag v4.37.0 (runtime contract tests are still pending):

- The executable supports --config, --port, --cookie-file, --proxy, --impersonate, --db, --admin-token, --api-key, and --version.
- There is no --host flag in this tag; the listen host is read from config.json. Do not change the user's existing host setting implicitly.
- Config loading reads the explicit --config path when supplied. Otherwise it searches ./config.json and then $HOME/.config/gemini-web2api/config.json.
- ADMIN_TOKEN environment variable is used only when the loaded config has an empty admin_token. A non-empty configured token wins.
- The server binds with net.Listen before printing its startup banner. The Listening line is emitted only after the port is bound and can be used as a readiness hint.
- GET / returns JSON with status = "ok", version, and models.

The desktop process manager should pass the explicit config path and set the working directory to the existing installation root. It must not add secret-bearing command-line arguments.

## Endpoint inventory

| Area | Method and path | Intended use | Evidence status |
|---|---|---|---|
| Health | GET / | Reachability and server identity | Source verified in v4.37.0: status/version/models JSON; binary contract test pending |
| Models | GET /v1/models | Model discovery | Route registered in v4.37.0 behind API-key auth; payload/auth test pending |
| Chat completions | POST /v1/chat/completions | Explicit live generation test | Route registered in v4.37.0 behind API-key auth; payload/error test pending; may consume quota |
| Admin stats | GET /admin/api/stats | Native dashboard summary | Route registered in v4.37.0 behind admin auth; payload test pending |
| Admin logs | GET /admin/api/logs | Native log viewer | Route registered in v4.37.0 behind admin auth; query/format test pending |
| Admin login | POST /admin/api/login | Admin session creation | Source verified: JSON token body; returns HttpOnly session cookie; runtime test pending |
| Web Admin | /admin | Advanced administration | Route registered in v4.37.0; embedded-view compatibility remains unverified |

Upstream documentation:
- [Go server README](https://github.com/zexadev/gemini-web2api-go)
- [Example server configuration](https://github.com/zexadev/gemini-web2api-go/blob/v4.37.0/config.example.json)

The Web Admin remains authoritative for advanced Cookie Pool, Proxy Pool, and settings operations. Do not reproduce these internals with direct DB access.

## Authentication boundaries

Source-verified for v4.37.0:
- Admin API protected routes accept Authorization: Bearer <admin-token> or a valid admin session cookie.
- POST /admin/api/login accepts a JSON token and returns the gemini_admin_session cookie.
- The upstream source also accepts ?token= for admin authorization. The desktop application must not use query-string credentials because URLs can leak through history and logs.
- OpenAI-compatible routes are wrapped in the API-key middleware; exact key header precedence and error responses still require a runtime contract test.

Credentials must not be included in URLs, log messages, exception text, or user-visible diagnostics.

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
| v4.37.0 | Source verified; runtime test pending | Source verified; runtime test pending | Routes/auth source verified; payload tests pending | Routes source verified; auth/payload tests pending | Latest release metadata and Windows x64 asset digest captured; updater tests pending |

No endpoint is marked fully runtime-verified yet. The first integration pass must run local contract tests against the exact Windows binary, capture representative success/error responses with secrets removed, and add automated tests.

## Change procedure

When a new server version is supported:

1. Record the exact tag and binary checksum.
2. Compare relevant upstream source/API behavior.
3. Run local contract tests against the binary.
4. Update this matrix and capability detection.
5. Keep fallback behavior for previously supported versions where feasible.
