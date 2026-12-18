# Security Model

## Trust boundaries

The desktop app runs under the current Windows user and controls a separate Go server process. The Go server owns its SQLite database and its credential storage. The desktop app must not assume that protecting its own files also protects data already stored by the server.

## Secrets

- Never log or display full admin tokens, API keys, Google cookies, or authorization headers.
- Redact values from process output, HTTP diagnostics, exception messages, and support bundles.
- Do not pass secrets through command-line arguments because process command lines may be observable.
- Diagnostics credentials stay in memory through `SecretValue` / `ServerCredentials`; their string representations are redacted, and credentials are not written to `desktop/settings.json`.
- Known credential values plus bearer, query-parameter, cookie, and `sk-gemini-` key patterns are redacted before truncation in admin stats samples, admin log messages/raw text, and OpenAI error details.
- Admin and OpenAI clients send credentials only in `Authorization: Bearer` headers. They never use query-string credentials, cookies, login sessions, or the `/admin/api/apikey` live-key endpoint.
- Dedicated diagnostics HTTP handlers disable cookies, automatic redirects, and proxies so credentials cannot be replayed or forwarded to another location.
- Prefer Windows DPAPI for secrets that are created and owned exclusively by the desktop app. (DPAPI is not part of the current diagnostics increment.)
- Keep the Go server's existing configuration format compatible. If the server reads an admin token from plaintext config.json, DPAPI does not encrypt that file.
- Existing Google cookie records in the server SQLite database have been observed as plaintext in the current setup. The desktop application cannot retroactively encrypt those records; this requires an upstream storage change.
- Runtime contract tests generate ephemeral credentials per run, pass the admin token through a temp config and API key through the child's environment (never command-line arguments), verify the pinned binary SHA-256 before launch, use an isolated temp database and random loopback port, never read the user's secret files, and remove only their own child process and temp directory.

## Local network exposure

- Default to 127.0.0.1.
- Warn clearly before using a non-loopback bind address or endpoint.
- Do not silently change a user's current bind configuration.
- Treat the Admin API as privileged even when it is loopback-only.

## Process ownership and termination

- The app may stop only a child process that it launched and still positively identifies.
- Never kill by executable name, PID alone, or listening port.
- The current manager stores PID, canonical executable path, and process start time in a desktop-owned JSON record, and validates the values again immediately before termination. This is an initial implementation and still needs Windows runtime tests, including process-restart recovery.
- A force-stop is offered only after explicit confirmation; because v4.37.0 has no graceful shutdown path, in-flight requests can be interrupted.
- Startup validation requires the child's own `Listening:` banner (emitted after its socket bind) as well as the matching health response; a compatible external server becoming reachable is not enough to claim the child is ready.
- Standard output/error are drained to avoid pipe deadlocks; raw child output is not persisted to disk.
- The native UI stores only the selected executable/config paths in `desktop/settings.json`. No admin token, API key, or cookie is copied into desktop preferences.
- The Windows desktop app uses a named Local mutex to prevent duplicate controller instances.
- Closing the main window hides the UI to the tray; it does not stop the Go server. Quit prompts when the endpoint is active or process ownership is uncertain and always leaves the server untouched.
- A server that predates the desktop app is external and must remain outside stop/restart control.
- The v4.37.0 source path does not implement a graceful HTTP-server shutdown. Do not call force termination "graceful".
- Any force stop must be a separate, user-confirmed action that warns active requests may be interrupted; it must be bounded and target only the positively identified owned process.
- Closing the desktop window to tray does not stop the server. On app exit, the user must be told explicitly whether the owned server will also be terminated.

## Filesystem and updates

- Never overwrite a binary while it is running.
- Verify release checksums before launching downloaded files.
- Restrict updater writes to the managed application directory.
- Preserve config.json, the SQLite database, and existing secrets.
- Stage new binaries side-by-side and keep a last-known-good version for rollback.
- Do not follow arbitrary paths supplied by release metadata without validating the selected asset and destination.

## Server-owned data

- Never directly write the Go server's SQLite database.
- Do not attempt to decrypt, migrate, or reformat server-managed cookie records.
- Runtime settings must go through supported Admin API endpoints.
- Backups or data migrations require explicit user-visible behavior and tests.

## Diagnostics and support bundles

Diagnostics should include endpoint reachability, server version when available, process state, sanitized error details, and tested capability flags. They must exclude request bodies by default and must not include cookies, API keys, admin tokens, or raw authorization headers.

Current implementation:
- Read-only diagnostics check health/version first and skip all admin, API-key, and model requests when the server is stopped or the port is used by an unrelated service.
- Admin authentication, API-key authentication, model discovery, and live generation are reported separately with actionable summaries and next steps.
- Server versions other than the pinned v4.37.0 are marked unverified and make no capability claims.
- Live generation is gated behind explicit confirmation that upstream quota may be consumed, a reachable server, verified version/capabilities, and an API key; read-only diagnostics never call chat completions.
- Runtime contract tests exercise only read-only/auth/validation routes and do not perform successful chat generation, create admin login sessions, fetch the live API key, or delete logs.
