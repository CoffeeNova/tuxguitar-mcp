# CI and release pipeline: design

Status: draft for review. Date: 2026-11-29. Size: small-to-medium change (one workflow file, a few AOT-related code edits, small test and docs edits).

## Intent

Every push to `main` builds the solution on Windows, Linux and macOS, runs the tests, and publishes a new GitHub Release with ready-to-run artifacts of the MCP server. The main artifact is a single native executable per OS (Native AOT), so a user registers the server in an MCP client by file path, with no .NET runtime installed.

## Goals

- Push to `main` produces a release only if build and tests pass on all three OSes and all native executables were built and smoke-tested.
- Artifacts per release: `win-x64` (zip), `linux-x64` (tar.gz), `osx-arm64` (tar.gz), each containing the native server executable and the license texts; plus one portable framework-dependent zip (`dotnet TuxGuitar.Mcp.dll`).
- Unique, increasing version per release: tag and release name `v1.0.<run number>`. The same version is stamped into the assemblies, so `tuxguitar_ping` reports it.
- The native executable is verified by the existing stdio acceptance test, run against the published executable instead of `dotnet <dll>`.
- A manual trigger (`workflow_dispatch`) runs the same build and tests without publishing, so the pipeline can be debugged without a push to `main`.

## Non-goals

- Pull request validation, scheduled builds, signing or notarizing the executables, Intel macOS, ARM Linux and Windows ARM, NuGet publishing, installers, third-party notice generation.
- Releases for documentation-only pushes (see "My calls").

## Anti-goals

- A release containing an executable that was not tested.
- A half-published release (a tag or release page exists but some artifacts are missing).
- Secrets or personal data in the workflow, release notes or archives.

## Constraints

- GitHub-hosted runners: `windows-latest`, `ubuntu-latest`, `macos-latest` (Apple Silicon, so the macOS RID is `osx-arm64`). Native AOT cannot cross-compile between OSes, so each executable is built on its own OS.
- .NET 10 SDK, installed by `actions/setup-dotnet`. `TreatWarningsAsErrors` stays on, so the AOT and trim analyzers must produce zero warnings.
- Linux native AOT needs clang and zlib headers; the workflow installs them if the runner image lacks them.
- Pushing `.github/workflows/*` requires the `workflow` scope on the GitHub token. The current `gh` login has the default scopes only, so one more interactive `gh auth refresh -s workflow` is needed before the first push of the workflow file.
- The first push of the workflow file is itself a push to `main`, so it produces the first release (`v1.0.<n>`) if everything is green.
- No local AOT build is possible on the author's machine (no MSVC C++ build tools); AOT is verified in CI.

## Licensing consideration (flagged, my call)

The Gp5 library is LGPL-3.0-only and the spec said the MIT server uses it as a separate assembly. A Native AOT executable links both into one binary. LGPL-3.0 allows combined works under conditions that include giving the user the means to relink with a modified library version (section 4, https://www.gnu.org/licenses/lgpl-3.0.html). I am not giving legal advice. My proposal: every native archive contains `LICENSE` (MIT), `LICENSE-LGPL-3.0` (the Gp5 license) and a short `NOTICE.txt` stating that the executable is a combined work, where the complete source is (the repository URL and the tag of this release) and that the framework-dependent zip keeps the Gp5 library as a separate DLL. The README "License and provenance" section gets the same statement. If the author wants stricter handling, the framework-dependent zip is the LGPL-clean artifact.

## Approaches

1. **Matrix of native runners (chosen).** Each OS builds, tests, publishes AOT and smoke-tests its own executable; a final job collects artifacts and creates the release. Costs three runners per push. Native executables of about 15 MB and no runtime dependency.
2. One Ubuntu job. Cannot produce AOT executables for Windows or macOS; only a portable zip. Rejected: misses the main goal.
3. Self-contained single-file without AOT (fallback). About 70 MB per executable, no code changes. Used only if AOT proves unworkable with the MCP SDK; then I stop and ask before switching.

## Design

### Workflow `.github/workflows/release.yml`

- Triggers: `push` to `main` (with `paths-ignore` for `**/*.md` and `docs/**`), and `workflow_dispatch` with a boolean input `publish` (default false).
- `permissions: contents: read` at workflow level; the release job alone gets `contents: write`.
- `concurrency: group: release-${{ github.ref }}, cancel-in-progress: false`, so two quick pushes do not publish at the same time.
- Version: computed once, in the first step of each job, as `1.0.${{ github.run_number }}` (the matrix jobs share the run number, so all artifacts carry the same version). Passed to MSBuild as `-p:Version=...` so the assembly informational version equals the tag without the leading `v`.
- Job `build` (matrix: `windows-latest` / `win-x64`, `ubuntu-latest` / `linux-x64`, `macos-latest` / `osx-arm64`), `fail-fast: true`:
  1. checkout, setup-dotnet (10.0.x), install clang and zlib on Linux if missing;
  2. `dotnet build -c Release` (zero warnings) and `dotnet test -c Release --no-build` for the whole solution;
  3. `dotnet publish src/TuxGuitar.Mcp -c Release -r <rid> -p:PublishAot=true -p:Version=...` into a staging folder;
  4. smoke test: `dotnet test tests/TuxGuitar.Mcp.Tests -c Release --no-build --filter StdioIntegration` with the environment variable `TUXGUITAR_MCP_SERVER_EXE` pointing at the published executable;
  5. package: add `LICENSE`, `LICENSE-LGPL-3.0`, `NOTICE.txt`; zip on Windows, tar.gz on Linux and macOS (keeps the executable bit); name `tuxguitar-mcp-v<version>-<rid>.<ext>`;
  6. upload as a workflow artifact.
- Job `portable` (ubuntu): `dotnet publish -c Release` (framework-dependent), zip as `tuxguitar-mcp-v<version>-portable.zip`, upload.
- Job `release` (needs `build` and `portable`; runs on push to `main`, or on dispatch when `publish` is true): downloads all artifacts, creates the release in one command with `gh release create v<version> <all files> --target <sha> --title v<version> --generate-notes`. One command with all files means no half-published release.
- Action versions are pinned by major tag (`@v<n>`), verified to exist when the file is written.

### Code and test changes for AOT

- `TuxGuitar.Mcp`: `PublishAot` is passed on the command line (not set in the csproj), so normal builds and tests stay JIT; the csproj gets `IsAotCompatible` (and the Gp5 csproj too) so analyzers flag trim and AOT problems on every build.
- A source-generated `JsonSerializerContext` for the DTO types and tool argument types (`BeatDto`, `NoteDto`, `JsonElement?` bend), passed to the MCP server registration so tool parameter binding does not use runtime reflection. Exact registration API is verified against the 2.4.0 package.
- `TuxGuitar.Mcp.Tests`: `StdioIntegrationTests` launches `TUXGUITAR_MCP_SERVER_EXE` when set, otherwise `dotnet <dll>` as today.
- Add `.gitattributes` with `*.gp5 binary` so golden fixtures are never altered by line-ending conversion on any OS.
- Docs: README gets an "Install from a release" section, a build-from-source note about AOT, the updated licensing statement, and the pipeline description; `AGENTS.md` gets a short "CI and release" note.

## My calls (change any of these)

- Version scheme `1.0.<run number>`, tags `v1.0.<n>`. The major and minor stay `1.0` until you decide otherwise; a new minor needs a one-line edit in the workflow.
- `paths-ignore` for docs and markdown, so documentation-only pushes do not create releases.
- Platforms: `win-x64`, `linux-x64`, `osx-arm64` only.
- The AOT build is the primary artifact; the portable zip is secondary and carries the Gp5 library as a separate DLL.
- Archives include license files and a `NOTICE.txt` as described above.
- `workflow_dispatch` dry run (no publish by default) and the stdio smoke test on the native executable.

## Risks

- The MCP SDK or the Hosting stack may produce trim or AOT warnings that cannot be removed with source-generated JSON alone. If a warning cannot be fixed within reason, I stop and ask whether to switch to the fallback (approach 3).
- Native AOT on macOS and Linux runners may need extra packages; discovered only in CI.
- The first push to `main` containing the workflow will try to create `v1.0.<n>`; if a job fails, the failure is visible in the run and nothing is released.

## Left to the builder

- Exact action versions, the staging folder layout, the NOTICE.txt wording (within the statement above), and the name of the environment variable if a clearer one exists.
