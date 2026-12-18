# Release and Versioning

## Version scheme

Use semantic version tags:

- `vMAJOR.MINOR.PATCH` for stable releases (for example, `v0.1.0`).
- Optional prerelease suffixes may be used when validating a candidate (for example, `v0.2.0-rc.1`).

The desktop project defaults to version `0.1.0`. For a version tag, CI strips the leading `v` and passes the semantic version to `dotnet publish`.

## Release procedure

1. Ensure the intended source is on the branch selected for release and CI is green.
2. Update the project version and user-facing changelog/notes as appropriate.
3. Create and push a tag from the intended commit, for example:

   ```powershell
   git tag v0.1.0
   git push origin v0.1.0
   ```

4. The tag-triggered workflow runs Ubuntu restore/build/tests, then Windows x64 restore/build/tests and self-contained publish.
5. After the Windows package job succeeds, the release job downloads the ZIP artifact and creates a GitHub Release with generated notes and `GeminiWeb2API-Desktop-win-x64.zip`.
6. Verify the release asset download and SHA-256 before sharing it.

## CI artifacts versus GitHub Releases

Normal branch pushes produce an Actions artifact with 14-day retention. It is a preview/test package, not a permanent release.

A `v*` tag triggers the release job. The ZIP attached to the GitHub Release is the durable public distribution artifact until that release is edited or removed.

## Package contents

The Windows package is self-contained for `win-x64`; it includes the .NET runtime and Avalonia dependencies. It does not include the Go server binary. Users select their existing Go executable and `config.json` on first launch.

## Release gates

A green CI run verifies restore/build/tests and that the ZIP was produced. It does not replace:
- Manual launch verification on a supported Windows 11 machine.
- End-to-end start/force-stop verification against the exact supported Go server binary.
- Review of the release notes, SHA-256, and package contents.
