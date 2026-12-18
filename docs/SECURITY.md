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
- Validate PID, executable path, process start time, and retained ownership metadata before termination.
- A server that predates the desktop app is external and must remain outside stop/restart control.
- Shutdown must be bounded; do not wait indefinitely during application exit.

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
