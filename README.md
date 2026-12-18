# Gemini Web2API Desktop

A native Windows desktop companion for the existing Gemini Web2API Go server. The desktop application manages the upstream server process and provides a focused native interface; it does **not** rewrite, fork, or replace the Go backend.

> Project status: bootstrap in progress. This increment establishes the .NET solution, Avalonia shell, architecture boundaries, and project documentation. Server lifecycle, API integration, tray support, and managed updates are tracked as follow-up work.

## Approved product decisions

| Area | Decision |
|---|---|
| UI framework | Avalonia UI |
| Language/runtime | C# / .NET 10 LTS |
| UI architecture | MVVM |
| Code architecture | Clean Architecture |
| Admin experience | Hybrid: native daily workflow + upstream Web Admin for advanced operations |
| Windows startup | Manual; the desktop app does not auto-start with Windows |
| Server updates | Managed, checksum-verified, staged, and applied only after user approval |
| Backend | Existing upstream Go executable; no Docker or Go installation required for end users |

## Repository layout

- **src/GeminiWeb2API.Desktop** — Avalonia application, views, and ViewModels.
- **src/GeminiWeb2API.Application** — use cases, contracts, and application models.
- **src/GeminiWeb2API.Domain** — framework-independent domain types and invariants.
- **src/GeminiWeb2API.Infrastructure** — process, HTTP, filesystem, Windows, and update adapters.
- **tests/GeminiWeb2API.UnitTests** — fast unit tests.
- **docs** — architecture, API contract, security, and roadmap.

## Requirements

- .NET 10 SDK (10.0.100 or a later 10.0 feature band).
- Windows 10/11 for the intended desktop experience.
- Git.

## Build

~~~powershell
dotnet restore GeminiWeb2API.sln
dotnet build GeminiWeb2API.sln --configuration Release
dotnet test GeminiWeb2API.sln --configuration Release
~~~

Run the desktop application:

~~~powershell
dotnet run --project src/GeminiWeb2API.Desktop/GeminiWeb2API.Desktop.csproj
~~~

## Runtime data model

The current known server installation uses %LOCALAPPDATA%/GeminiWeb2API for runtime files. The desktop app must preserve the existing config.json, SQLite database, and secrets when adding versioned binaries or applying updates. Final path-discovery behavior will be implemented and documented with the process manager.

## Non-negotiable safety rules

1. Bind to loopback by default; warn before using a non-loopback endpoint.
2. Never terminate a server process unless this desktop app started it and still owns that process identity.
3. Never write directly to the server SQLite database.
4. Never log cookies, API keys, or admin tokens.
5. Treat the Go server's deployment configuration and its runtime database-backed settings as separate concerns.
6. Verify the exact API contract against supported upstream server versions before depending on it.
7. Keep desktop-application updates separate from Go-server binary updates.

## Project tracking

The authoritative parent is [Epic #1](https://github.com/MohamedXIV/Gemini-Web2API/issues/1).

- [#2 Bootstrap .NET 10 solution and Avalonia shell](https://github.com/MohamedXIV/Gemini-Web2API/issues/2)
- [#3 Architecture, security, API contract, and roadmap docs](https://github.com/MohamedXIV/Gemini-Web2API/issues/3)
- [#4 Server lifecycle and system tray](https://github.com/MohamedXIV/Gemini-Web2API/issues/4)
- [#5 API clients and connection diagnostics](https://github.com/MohamedXIV/Gemini-Web2API/issues/5)
- [#6 Native dashboard and hybrid Web Admin](https://github.com/MohamedXIV/Gemini-Web2API/issues/6)
- [#7 Managed server updates and rollback](https://github.com/MohamedXIV/Gemini-Web2API/issues/7)
- [#8 CI, Windows packaging, and release workflow](https://github.com/MohamedXIV/Gemini-Web2API/issues/8)

See docs/ROADMAP.md for execution order and acceptance gates.
