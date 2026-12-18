# Roadmap and Execution Tracker

Parent: [Epic #1 — Gemini Web2API Desktop](https://github.com/MohamedXIV/Gemini-Web2API/issues/1)

This roadmap is updated with the implementation. GitHub Issues are the current authoritative task tracker. GitHub Projects could not be accessed through the active Project authorization during initial setup, so no Project board is claimed to exist.

## Execution order

| Phase | Issue | Scope | Status | Depends on |
|---|---|---|---|---|
| 0 — Bootstrap | [#2](https://github.com/MohamedXIV/Gemini-Web2API/issues/2) | .NET solution, Avalonia shell, project references, first unit tests | In progress | — |
| 0 — Documentation | [#3](https://github.com/MohamedXIV/Gemini-Web2API/issues/3) | Architecture, security, API contract, roadmap | In progress | Parallel with #2 |
| 1 — Lifecycle | [#4](https://github.com/MohamedXIV/Gemini-Web2API/issues/4) | Process manager, ownership, state monitoring, tray | Ready | #2, #3 |
| 2 — Diagnostics | [#5](https://github.com/MohamedXIV/Gemini-Web2API/issues/5) | Admin/API clients, health, auth, models, live generation | Ready | #2, #3, coordinate #4 |
| 3 — Native UI | [#6](https://github.com/MohamedXIV/Gemini-Web2API/issues/6) | Dashboard, logs, models, hybrid Web Admin | Ready | #2–#5 |
| 4 — Updates | [#7](https://github.com/MohamedXIV/Gemini-Web2API/issues/7) | Release discovery, SHA-256, staging, rollback | Ready | #2–#4 |
| 5 — Delivery | [#8](https://github.com/MohamedXIV/Gemini-Web2API/issues/8) | CI, tests, Windows x64 packaging, release process | Ready | #2–#7 |

## Current increment

### Bootstrap
- [x] Create the implementation branch.
- [x] Create parent Epic and child Issues.
- [x] Add the solution and initial projects.
- [x] Add the first Avalonia shell and navigation.
- [x] Add domain endpoint validation and unit tests.
- [x] Correct the Avalonia package pins to the published 11.3.24 line.
- [x] Fix the unescaped ampersand in MainWindow.axaml.
- [x] Fix the namespace/type collision in App.axaml.cs by explicitly deriving from Avalonia.Application.
- [x] Run restore/build/test on .NET 10 in GitHub Actions.
- [ ] Manually launch the Windows desktop app and verify the initial window.
- [ ] Close #2 only after all acceptance criteria are met.

### Documentation
- [x] Create architecture boundaries and project dependency rules.
- [x] Record known server paths and defaults as user-environment facts.
- [x] Separate upstream documented routes from endpoints still requiring binary-level validation.
- [x] Record process-ownership and secret-handling rules.
- [x] Draft and review architecture documents against the bootstrap structure.
- [ ] Complete the API/source audit against the pinned Go server version and record findings in #3.

## Latest verification snapshot — 2026-12-18

- Repository visibility is public; the GitHub-hosted runner now provisions and executes jobs.
- Earlier CI runs #50201190645 and #50201238934 completed Restore but failed at Build with CS0118 because Application resolved to the solution namespace rather than Avalonia's base class.
- Fixed in commit d7c188f602d708c628515e88a577a8ac3c6df7a2: App now explicitly derives from Avalonia.Application.
- CI run [#50203051549](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50203051549) succeeded on 2026-12-18: Restore passed, Release Build succeeded with 0 warnings and 0 errors, and all 7 unit tests passed (0 failed, 0 skipped).
- The desktop window remains a bootstrap shell only. Process control, API calls, tray behavior, and updates are not implemented yet. Manual Windows launch remains an outstanding acceptance criterion.

## Completion policy

An Issue is not complete because code was merely written. It can be closed only when its acceptance criteria are met and evidence is recorded: successful build/test, manual verification, or a contract test against the relevant server binary.

When implementation begins on an Issue:
1. Add a progress comment with branch and current scope.
2. Keep the Issue open while work is in progress.
3. Update this roadmap whenever the implementation state changes.
4. Close the Issue only after verifying its acceptance criteria.
5. Update the Epic checklist and status after each phase.

## Out of scope for the bootstrap increment

- Rewriting or forking the Go server.
- Direct database manipulation.
- Recreating all advanced upstream admin screens natively.
- Automatic Windows startup.
- Silent or unverified updates.
