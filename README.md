# Gemini Web2API Desktop

A native Windows desktop companion for the existing Gemini Web2API Go server. It manages the upstream server process and provides a focused native interface; it does **not** rewrite, fork, or replace the Go backend.

> **Current status:** the first self-contained Windows x64 preview package has been built and uploaded by CI. The native dashboard, health probe, ownership-aware process controls, system tray, and single-instance guard are implemented. Actual Windows 11 launch and end-to-end testing against a user's existing server installation remain required before calling this a stable release.

## Product decisions

| Area | Decision |
|---|---|
| UI framework | Avalonia UI |
| Language/runtime | C# / .NET 10 |
| UI architecture | MVVM |
| Code architecture | Clean Architecture |
| Admin experience | Hybrid: native daily workflow + upstream Web Admin for advanced operations |
| Windows startup | Manual; the desktop app does not auto-start with Windows |
| Server updates | Managed, checksum-verified, staged, and applied only after user approval (planned) |
| Backend | Existing upstream Go executable; no Docker or Go installation required for end users |

## Current features

- Read-only local health discovery using the Go server's `GET /` health contract.
- Dashboard display of server state, endpoint, and detected server version.
- Explicit distinction between a stopped endpoint, a compatible external server, and an unrelated service occupying the port.
- Start the Go server using the selected existing executable and `config.json`.
- Process ownership record uses PID, executable path, and process start time; identity is revalidated before a stop.
- Startup readiness requires the child process's `Listening:` banner and a healthy `GET /` response.
- Force Stop is separately labelled and requires an explicit confirmation. Upstream v4.37.0 does not expose a graceful shutdown path, so active requests may be interrupted.
- System tray menu: Open Dashboard, Refresh Server Status, Open Web Admin, and Quit.
- Closing the main window hides it to the tray. A named mutex prevents multiple desktop controller instances.
- Desktop preferences persist only executable/config paths; no tokens, API keys, or cookies are copied into the desktop settings file.

Authenticated Admin/API diagnostics, model discovery, native log viewing, and managed Go-server updates are tracked follow-up work.

## Download the Windows preview

Successful pushes to `main` or `desktop/**` produce a self-contained Windows x64 Actions artifact named `GeminiWeb2API-Desktop-win-x64`. It is retained for 14 days.

- [Latest GitHub Actions runs](https://github.com/MohamedXIV/Gemini-Web2API/actions/workflows/ci.yml)
- [Project roadmap](docs/ROADMAP.md)

Release tags use `vMAJOR.MINOR.PATCH`. Pushing a version tag runs the same validation/package pipeline and publishes the ZIP plus `SHA256SUMS.txt` as a GitHub Release. See [docs/RELEASING.md](docs/RELEASING.md).

## First launch and server setup

1. Verify the ZIP hash against `SHA256SUMS.txt`, then extract the Windows x64 ZIP to a normal writable folder.
2. Run `GeminiWeb2API.Desktop.exe`. No separate .NET runtime installation is required for the self-contained package.
3. On the Server Process Control panel, select the existing `gemini-web2api-go*_windows_amd64.exe` and the existing `config.json` under `%LOCALAPPDATA%\GeminiWeb2API`. The app may discover a single unambiguous executable automatically; if multiple versions exist, choose explicitly.
4. Save the paths. The preferences file is `%LOCALAPPDATA%\GeminiWeb2API\desktop\settings.json`.
5. Refresh the dashboard. If the server is already running outside the desktop app, it is shown as an external server and remains usable, but the desktop app will not stop it.
6. To test managed startup, make sure the configured endpoint is stopped first, then use Start server. The app will not kill or replace an external process.

The desktop app does not change the server's configuration, SQLite database, or secret files. It starts the Go executable with an explicit `--config` path and inherits the current user's environment.

## Safety notes

- The default endpoint is loopback at `http://127.0.0.1:8083`; the current first increment still uses the user's known local endpoint as its default.
- Never terminate a process unless the desktop app started it and can still verify its identity.
- Never write directly to the Go server SQLite database.
- Never log cookies, API keys, or admin tokens.
- The upstream Go server v4.37.0 has no verified graceful-shutdown route. Force Stop may interrupt in-flight requests.
- Do not test process management against a production server while requests are active.
- The existing Go server stores its own configuration, database, and secrets; desktop path preferences are separate.

## Repository layout

- **src/GeminiWeb2API.Desktop** — Avalonia application, views, ViewModels, tray, and composition root.
- **src/GeminiWeb2API.Application** — use cases, contracts, and application models.
- **src/GeminiWeb2API.Domain** — framework-independent domain types and invariants.
- **src/GeminiWeb2API.Infrastructure** — process, HTTP, filesystem, Windows, and update adapters.
- **tests/GeminiWeb2API.UnitTests** — unit tests.
- **docs** — architecture, API contract, security, roadmap, and release policy.

## Build from source

Requires the .NET 10 SDK.

~~~powershell
dotnet restore GeminiWeb2API.sln
dotnet build GeminiWeb2API.sln --configuration Release
dotnet test GeminiWeb2API.sln --configuration Release
dotnet run --project src/GeminiWeb2API.Desktop/GeminiWeb2API.Desktop.csproj
~~~

## Project tracking

The authoritative parent is [Epic #1](https://github.com/MohamedXIV/Gemini-Web2API/issues/1).

- [#2 Bootstrap .NET 10 solution and Avalonia shell](https://github.com/MohamedXIV/Gemini-Web2API/issues/2)
- [#3 Architecture, security, API contract, and roadmap docs](https://github.com/MohamedXIV/Gemini-Web2API/issues/3)
- [#4 Server lifecycle and system tray](https://github.com/MohamedXIV/Gemini-Web2API/issues/4)
- [#5 API clients and connection diagnostics](https://github.com/MohamedXIV/Gemini-Web2API/issues/5)
- [#6 Native dashboard and hybrid Web Admin](https://github.com/MohamedXIV/Gemini-Web2API/issues/6)
- [#7 Managed server updates and rollback](https://github.com/MohamedXIV/Gemini-Web2API/issues/7)
- [#8 CI, Windows packaging, and release workflow](https://github.com/MohamedXIV/Gemini-Web2API/issues/8)
