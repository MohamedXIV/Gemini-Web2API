# Roadmap and Execution Tracker

Parent: [Epic #1 — Gemini Web2API Desktop](https://github.com/MohamedXIV/Gemini-Web2API/issues/1)

This roadmap is updated with the implementation. GitHub Issues are the current authoritative task tracker. GitHub Projects could not be accessed through the active Project authorization during initial setup, so no Project board is claimed to exist.

## Execution order

| Phase | Issue | Scope | Status | Depends on |
|---|---|---|---|---|
| 0 — Bootstrap | [#2](https://github.com/MohamedXIV/Gemini-Web2API/issues/2) | .NET solution, Avalonia shell, project references, first unit tests | In progress | — |
| 0 — Documentation | [#3](https://github.com/MohamedXIV/Gemini-Web2API/issues/3) | Architecture, API contract, security, roadmap | In progress | Parallel with #2 |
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
- [ ] Run restore/build/test on a .NET 10 environment. CI run #50199295798 failed before exposing any steps or runner assignment; root cause remains unverified.
- [ ] Update #2 with verification evidence after a successful build/test run.

### Documentation
- [x] Create architecture boundaries and project dependency rules.
- [x] Record known server paths and defaults as user-environment facts.
- [x] Separate upstream documented routes from endpoints still requiring binary-level validation.
- [x] Record process-ownership and secret-handling rules.
- [x] Draft and review the architecture documents against the bootstrap structure; deeper API review remains pending.
- [ ] Update #3 with any API/source findings.

## Latest verification snapshot

- Source files and docs have been committed to `desktop/bootstrap`.
- GitHub Actions run [#50199295798](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50199295798) reported `failure` in 3 seconds; the job returned zero steps and runner ID 0. The available connector did not expose the annotations/log blob, so the root cause is not yet known.
- The current execution environment does not include the .NET SDK. No successful build or test result is claimed yet.
- Run #50201106635 confirmed package restore succeeds after the Avalonia version correction, then found invalid unescaped `&` in `MainWindow.axaml` (line 109). Fixed as `&amp;` in commit `946b1cfd`; run [#50201190645](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50201190645) is now validating that fix.
- The desktop window is a bootstrap shell only. Process control, API calls, tray behavior, and updates are not implemented yet.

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
