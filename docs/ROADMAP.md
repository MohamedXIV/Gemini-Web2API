# Roadmap and Execution Tracker

Parent: [Epic #1 — Gemini Web2API Desktop](https://github.com/MohamedXIV/Gemini-Web2API/issues/1)

This roadmap is updated with the implementation. GitHub Issues are the current authoritative task tracker. GitHub Projects could not be accessed through the active Project authorization during initial setup, so no Project board is claimed to exist.

## Execution order

| Phase | Issue | Scope | Status | Depends on |
|---|---|---|---|---|
| 0 — Bootstrap | [#2](https://github.com/MohamedXIV/Gemini-Web2API/issues/2) | .NET solution, Avalonia shell, project references, first unit tests | In progress — manual Windows launch pending | — |
| 0 — Documentation | [#3](https://github.com/MohamedXIV/Gemini-Web2API/issues/3) | Architecture, security, API contract, roadmap | Complete — v4.37.0 runtime contract evidence recorded; issue closed and merged to `main` via PR #9 | Parallel with #2 |
| 1 — Lifecycle | [#4](https://github.com/MohamedXIV/Gemini-Web2API/issues/4) | Process manager, ownership, state monitoring, tray | In progress — safe lifecycle controls and tray committed; helper-process tests, exit monitoring, and manual Windows verification remain | #2, #3 |
| 2 — Diagnostics | [#5](https://github.com/MohamedXIV/Gemini-Web2API/issues/5) | Admin/API clients, health, auth, models, live generation | Complete (backend scope) — typed Admin/OpenAI clients, separated auth/models diagnostics, version-gated live generation, and v4.37.0 runtime contract tests merged to `main` via PR #9; native UI deferred to #6; issue closed | #2, #3, coordinate #4 |
| 3 — Native UI | [#6](https://github.com/MohamedXIV/Gemini-Web2API/issues/6) | Dashboard, logs, models, hybrid Web Admin | Ready | #2–#5 |
| 4 — Updates | [#7](https://github.com/MohamedXIV/Gemini-Web2API/issues/7) | Release discovery, SHA-256, staging, rollback | Ready | #2–#4 |
| 5 — Delivery | [#8](https://github.com/MohamedXIV/Gemini-Web2API/issues/8) | CI, tests, Windows x64 packaging, release process | CI/package complete; tag-triggered Release and manual Windows launch verification pending | #2–#7 |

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

### Documentation and upstream contract
- [x] Create architecture boundaries and project dependency rules.
- [x] Record known server paths and defaults as user-environment facts.
- [x] Record process launch flags, config precedence, and startup readiness from v4.37.0 source.
- [x] Record the v4.37.0 health route and registered API/admin route inventory.
- [x] Record the absence of a graceful shutdown path in the v4.37.0 startup flow.
- [x] Record process-ownership and force-stop safety requirements.
- [x] Implement read-only health discovery against GET /, including external-server and port-conflict classification.
- [x] Add ownership-aware Go process manager contract, safe start gating, persisted process identity, and explicit confirmed force-stop API.
- [x] CI run #50204912586 passed: Release Build 0 warnings/0 errors; 14/14 tests passed.
- [x] Run runtime contract tests against the exact Windows binary (SHA-256 `427f076aaf0c6e87b291b5c06065299d3355b40abac68fa66be73502fc947cdb`): 6/6 contract tests passed, verifying health, admin auth/config/stats/logs, models, API-key protection checks, and chat auth/validation error shapes with no live Gemini generation.
- [x] Windows x64 packaging workflow: CI run #50207981671 passed Ubuntu and Windows build/tests, self-contained publish, ZIP + SHA256SUMS packaging, and artifact upload.
- [x] Downloaded and integrity-checked the uploaded ZIP; GitHub artifact SHA-256 `bfd533178dd1f0d6d6d5f22ed328b44e31b050a0909ec713183a4178c229ee78`.
- [x] Added a tag-based GitHub Release job and `docs/RELEASING.md`; first tagged release still needs to be exercised.
- [x] The release pipeline now validates tag format, stamps the app version, generates `SHA256SUMS.txt`, and attaches both the package and checksum to GitHub Releases. First tag-triggered release remains untested.
- [x] Recorded v4.37.0 runtime verification evidence in API-CONTRACT.md, ARCHITECTURE.md, and SECURITY.md.
- [x] Close #3 after review/CI acceptance of the runtime verification evidence.

### Diagnostics and API clients (#5)
- [x] Add secret-safe in-memory credentials (`SecretValue`, `ServerCredentials`) with redacted string representations.
- [x] Add versioned `ServerContractCatalog` pinning only v4.37.0 as verified; all other versions are unverified with no capability claims.
- [x] Add read-only Admin API adapter: bearer-only auth check via GET /admin/api/config, typed stats/logs, redaction of error samples and log text; no cookies, login sessions, `/admin/api/apikey`, log deletion, or SQLite access.
- [x] Add OpenAI-compatible adapter: bearer-only model discovery, API-key verification with unauthenticated protection probe and reused models result, explicit non-streaming chat completion, typed errors, redaction, and separate read-only/live timeouts.
- [x] Add diagnostics orchestration separating health, admin auth, API-key auth, model discovery, and live generation; skip all checks when stopped/port-conflicted; gate live generation on explicit quota confirmation, reachable server, verified version, API key, and valid input.
- [x] Register hardened API HTTP clients (cookies, redirects, proxies disabled) and diagnostics services in Infrastructure DI.
- [x] Add opt-in runtime contract suite gated by `GEMINI_WEB2API_CONTRACT_BINARY`: verifies pinned binary SHA-256, launches isolated temp server with generated credentials/random loopback port/temp DB, tests only read-only/auth/validation routes, and cleans up only its own child process and temp files.
- [x] Local verification: Release build 0 warnings/0 errors; 63 unit tests passed (6 contract tests skipped without env var); with pinned binary env var set, 69/69 tests passed (63 unit + 6 contract).
- [x] Close #5 after verifying the diagnostics backend scope and runtime contract evidence; native UI work is tracked in #6.
- [ ] Wire credentials entry, diagnostics/models UI, and visible live-generation confirmation UI in Issue #6. Successful live generation remains explicit-confirmation-only and was not run automatically.

## Latest verification snapshot — 2026-12-18

- Repository visibility is public; the GitHub-hosted runner now provisions and executes jobs.
- CI run [#50207981671](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50207981671) completed successfully on the latest branch commit: Ubuntu restore/build/tests green; Windows restore/build/tests green; self-contained `win-x64` publish, ZIP packaging, and artifact upload all succeeded. The Windows package job also emits `SHA256SUMS.txt` alongside the ZIP.
- The Windows-specific closed-port classification failure from #50206880082 (13/14) was fixed by recognizing the definitive nested `SocketError.ConnectionRefused` error. The fix passed the Windows test job in #50207221093.
- Latest Actions artifact: [GeminiWeb2API-Desktop-win-x64](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50207981671/artifacts/17187227052), 47,916,426 bytes, currently retained by GitHub Actions. The preceding artifact from run #50207221093 was downloaded and integrity-tested locally; its inner distribution ZIP SHA-256 is `53128e5175b4f65aa03e1886bd7ce73ae444a531d2de40ee6afe77ab5b557872`.
- CI run [#50203051549](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50203051549) succeeded: Restore passed, Release Build succeeded with 0 warnings and 0 errors, and all 7 unit tests passed (0 failed, 0 skipped).
- The CS0118 namespace/type collision was fixed in commit d7c188f602d708c628515e88a577a8ac3c6df7a2.
- The upstream latest-stable endpoint returned v4.37.0 (published 2026-12-17). The Windows x64 asset and its SHA-256 digest are recorded in API-CONTRACT.md.
- The v4.37.0 source audit confirmed a --config launch path, readiness banner emitted after port bind, and GET / health JSON. It did not find a graceful shutdown endpoint or a signal-driven http.Server.Shutdown path.
- Commit c200d30d8b4e0ad1e80c0eb741eea1d44ded1fd7 adds asynchronous GET / health probing, server version display, a Dashboard Refresh command, and three local tests for healthy external server, unrelated service/port conflict, and closed port. CI run #50204072851 found a missing Xunit using directive; fixed in commit e4a6fcccf4eb0f358e3c5fa0ab3b9afc615e7ddc. Follow-up run [#50204220492](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50204220492) passed on that corrected commit: Release Build 0 warnings/0 errors; 10 tests passed, 0 failed, 0 skipped.
- Commit [222875c](https://github.com/MohamedXIV/Gemini-Web2API/commit/222875c0a6d3fd481d06e3aa7822e0a446a73bb3) adds the process manager contract/implementation, launch options, durable PID + executable path + process-start identity, safe Start gating, and a separately confirmed force-stop path. It also moves the health provider to HTTP-first with a TCP fallback only when HTTP connection fails.
- Commit [9007080](https://github.com/MohamedXIV/Gemini-Web2API/commit/90070805fbe5f68aca8ad945686aa40b372425a2) hardens startup ownership validation: the child `Listening:` banner is required alongside GET `/` health; stdout/stderr are drained but not persisted.
- CI run [#50205214181](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50205214181) passed: Release Build 0 warnings/0 errors; 14 tests passed, 0 failed, 0 skipped.
- Remaining in #4: helper-child-process runtime/recovery tests, automatic child-exit monitoring, and verification on Windows 11 using the exact server binary. The native Start/Force Stop UI, explicit confirmation, tray, and single-instance guard are implemented.
- Latest CI run [#50207981671](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50207981671) has all jobs green: Ubuntu build/test, Windows build/test, self-contained publish, ZIP + SHA256SUMS generation, and Actions artifact upload. Its tag-only GitHub Release job was correctly skipped for this branch push.
- Tag-based release automation and `docs/RELEASING.md` are committed. The first end-to-end tag-triggered GitHub Release has not been exercised; do not create a public release from this bootstrap branch without merging/choosing a release commit.
- Diagnostics backend increment on `desktop/bootstrap`: contract catalog/secret-safe credentials (`7c198ca`), read-only Admin API adapter (`224d431`), OpenAI-compatible API adapter (`e1ddc1e`), separated diagnostics orchestration and gated live generation (`c5b3a06`), hardened DI registration (`38dbe29`), and opt-in v4.37.0 runtime contract suite (`287e2d5`).
- Local verification on 2026-12-18: `dotnet restore` and Release build of `GeminiWeb2API.sln` succeeded with 0 warnings and 0 errors. Without `GEMINI_WEB2API_CONTRACT_BINARY`: 63 passed, 6 skipped, 0 failed (69 total). With the env var pointing at the pinned local v4.37.0 binary whose SHA-256 matches the recorded digest: 69 passed, 0 skipped, 0 failed (63 unit + 6 contract tests).
- Contract test coverage is limited to isolated read-only/auth/validation behavior: health v4.37.0, admin bearer config/stats/logs, model list with key check and unauthenticated probe, invalid API key errors, and chat 401/400 errors. Successful live generation, admin login sessions, the live API key route, and log deletion were deliberately not called. The user's existing server on `127.0.0.1:8083` was left untouched, and the contract fixture cleaned up its own temp child process.
- Scope decision for #5: diagnostics/models UI, credential entry, and visible live-generation confirmation UI are deferred to #6; this increment changed only Application/Infrastructure/tests/docs and kept credentials in memory (no DPAPI or secret persistence).
- PR [#9](https://github.com/MohamedXIV/Gemini-Web2API/pull/9) merged `desktop/bootstrap` into `main` at merge commit `a0f42e4`. PR CI run [#50219699373](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50219699373) and post-merge `main` CI run [#50219999488](https://github.com/MohamedXIV/Gemini-Web2API/actions/runs/50219999488) passed both Ubuntu and Windows jobs; tag-only release jobs were skipped. Issues #3 and #5 were closed with acceptance evidence; no tag or release was created. Remaining open work is tracked in #2, #4, #6, #7, #8, and Epic #1.

## Completion policy

An Issue is not complete because code was merely written. It can be closed only when its acceptance criteria are met and evidence is recorded: successful build/test, manual verification, or a contract test against the relevant server binary.

When implementation begins on an Issue:
1. Add a progress comment with branch and current scope.
2. Keep the Issue open while work is in progress.
3. Update this roadmap whenever the implementation state changes.
4. Close the Issue only after verifying its acceptance criteria.
5. Update the Epic checklist and status after each phase.

## Out of scope for the initial preview

- Formal code signing and a Windows installer/MSIX package.
- A tested production GitHub Release created from a version tag; the automation exists but the first tag-triggered run remains pending.


- Rewriting or forking the Go server.
- Direct database manipulation.
- Recreating all advanced upstream admin screens natively.
- Automatic Windows startup.
- Silent or unverified updates.
