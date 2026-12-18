# Security Model

## Trust boundaries

The desktop app runs under the current Windows user and controls a separate Go server process. The Go server owns its SQLite database and its credential storage. The desktop app must not assume that protecting its own files also protects data already stored by the server.

## Secrets

- Never log or display full admin tokens, API keys, Google cookies, or authorization headers.
- Redact values from process output, HTTP diagnostics, exception messages, and support bundles.
- Do not pass secrets through command-line arguments because process command lines may be observable.
- Prefer Windows DPAPI for secrets that are created and owned exclusively by the desktop app.
- Keep the Go server's existing configuration format compatible. If the server reads an admin token from plaintext config.json, DPAPI does not encrypt that file.
- Existing Google cookie records in the server SQLite database have been observed as plaintext in the current setup. The desktop application cannot retroactively encrypt those records; this requires an upstream storage change.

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
