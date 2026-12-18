# API Contract and Compatibility Matrix

## Contract policy

This file is the source of truth for endpoints used by native screens. A route is not considered implementation-ready merely because it appears in upstream documentation or in a local smoke-test script. It must be checked against an exact supported Go server version and covered by a test.

Do not use direct SQLite reads or writes as a substitute for an API endpoint.

## Known local defaults

| Setting | Current known value | Evidence status |
|---|---|---|
| Base URL | http://127.0.0.1:8083 | User's current launcher/test setup |
| API base URL | http://127.0.0.1:8083/v1 | User's current launcher/test setup |
| Web Admin | http://127.0.0.1:8083/admin | User's current launcher/test setup |
| Database | %LOCALAPPDATA%/GeminiWeb2API/data/gemini.db | User's current installation |
| Configuration | %LOCALAPPDATA%/GeminiWeb2API/config.json | User's current installation |
| Initial pinned server version | v4.37.0 | User-reported version on 2026-12-17; not asserted to be latest |

## Endpoint inventory

| Area | Method and path | Intended use | Evidence status |
|---|---|---|---|
| Health | GET / | Basic local reachability | Present in user's smoke-test setup; verify response schema |
| Models | GET /v1/models | Model discovery | Present in user's smoke-test setup; verify auth and payload |
| Chat completions | POST /v1/chat/completions | Explicit live generation test | Present in user's smoke-test setup; verify payload/errors; may consume quota |
| Admin logs | GET /admin/api/logs?format=text&tail=100 | Native log viewer | Documented upstream; verify against each supported release |
| Web Admin | /admin | Advanced administration | Present in user's current setup; verify embedded-view compatibility separately |

Upstream documentation:
- [Go server README](https://github.com/zexadev/gemini-web2api-go)
- [Example server configuration](https://github.com/zexadev/gemini-web2api-go/blob/main/config.example.json)

The upstream README documents Web Admin areas including overview, request metadata logs, proxy pool, cookie pool, system logs, settings, API key management, and About. It also documents the admin log endpoint above. Documentation on the upstream default branch can change; compatibility claims must be pinned to a release/tag or commit.

## Authentication boundaries

- Admin requests use the configured admin token through the exact upstream-supported mechanism.
- OpenAI-compatible requests use the configured API key.
- Credentials must not be included in URLs, log messages, exception text, or user-visible diagnostics.
- The exact header and error behavior must be tested for every supported server release before the client implementation is marked complete.

## Configuration precedence

Upstream documentation states that runtime settings persisted in the server database may take precedence over config.json and command-line defaults, while deployment-level settings such as listen address/port, database path, and admin token require restart handling. The app must model those categories explicitly.

## Version compatibility

| Go server version | Process launch | Health | Admin API | OpenAI API | Updates |
|---|---|---|---|---|---|
| v4.37.0 | To verify | To verify | To verify | To verify | To verify |

No endpoint is marked fully verified yet. The first integration pass must pin an upstream release, capture representative success/error responses with secrets removed, and add contract tests.

## Change procedure

When a new server version is supported:

1. Record the exact tag and binary checksum.
2. Compare relevant upstream source/API behavior.
3. Run local contract tests against the binary.
4. Update this matrix and capability detection.
5. Keep fallback behavior for previously supported versions where feasible.
