# CI and release pipeline Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every push to `main` builds and tests on Windows, Linux and macOS and publishes a GitHub Release with Native AOT server executables for `win-x64`, `linux-x64`, `osx-arm64` plus a portable framework-dependent zip.

**Architecture:** One workflow (`release.yml`) with a three-OS `build` matrix job (test, AOT publish, smoke test the executable through the existing stdio tests, package), a `portable` job and a `release` job that publishes everything in one `gh release create` call. A small Bash script packages archives. The server gets a source-generated JSON context so tool parameter binding needs no runtime reflection.

**Tech Stack:** GitHub Actions, .NET 10 SDK (`PublishAot`), `System.Text.Json` source generation, `ModelContextProtocol` 2.4.0, Bash, `gh`.

**Spec:** `docs/superpowers/specs/2026-11-29-ci-release-pipeline-design.md` (read it first; section names below refer to it).

## Global Constraints

- Runners: `windows-latest` (`win-x64`), `ubuntu-latest` (`linux-x64`), `macos-latest` (`osx-arm64`). Native AOT is built on its own OS.
- Version: `1.0.${{ github.run_number }}`, tag and release title `v1.0.<n>`, passed as `-p:Version=1.0.<n>`.
- Trigger: `push` to `main` with `paths-ignore: ["**/*.md", "docs/**"]`, and `workflow_dispatch` with boolean input `publish` (default false). Release job runs on push or when `publish` is true.
- Permissions: `contents: read` at workflow level, `contents: write` on the release job only. Concurrency group `release-${{ github.ref }}`, `cancel-in-progress: false`.
- Action majors (verified latest on 2026-11-29): `actions/checkout@v7`, `actions/setup-dotnet@v6`, `actions/upload-artifact@v7`, `actions/download-artifact@v8`.
- Archives: native = `tuxguitar-mcp-v<version>-<rid>.zip` (Windows) or `.tar.gz` (Linux, macOS); portable = `tuxguitar-mcp-v<version>-portable.zip`. Each archive holds one top-level folder named like the archive without extension, with the executable (or the published files for portable), `LICENSE` (MIT), `LICENSE-LGPL-3.0`, `NOTICE.txt`.
- `PublishAot` is passed on the command line only (never in a csproj), so normal builds and tests stay JIT. `TreatWarningsAsErrors` stays on; AOT and trim analyzers must give zero warnings.
- Server environment variables used by tests: `TUXGUITAR_MCP_SERVER_EXE` (path of a native executable to launch instead of `dotnet TuxGuitar.Mcp.dll`), `TUXGUITAR_MCP_EXPECTED_VERSION` (when set, the ping test asserts the exact version).
- Repo rules from `AGENTS.md` apply: `.editorconfig` (CRLF, UTF-8 no BOM, final newline), English only, no em-dash, Markdown not hard-wrapped, no Python or Node.js in committed code, committed scripts in Bash.
- No commits, pushes or branches without the user's explicit confirmation (Task 6 asks). No local AOT build is possible on this machine (no MSVC build tools); AOT is verified only in CI.

## Review Focus

- Release version equals the tag: the ping test asserts `ok <version>` when `TUXGUITAR_MCP_EXPECTED_VERSION` is set (Task 2), and the workflow sets it from the computed version (Task 4).
- A failed leg must not leave a partial release: the release job `needs` all other jobs and publishes with a single `gh release create` including every file (Task 4).
- Unix archives keep the executable bit: the packaging check lists the tar entry mode (Task 3).
- Every archive contains the three license files: the packaging check lists entries (Task 3).
- Tool parameter binding does not need runtime reflection: a test resolves every tool parameter type from the source-generated context only and deserializes a `BeatDto[]` with a bend object (Task 1).

---

### Task 1: AOT-ready server (source-generated JSON, analyzers)

**Files:**
- Create: `src/TuxGuitar.Mcp/Serialization/McpJsonContext.cs`, `src/TuxGuitar.Mcp/Serialization/McpSerialization.cs`
- Modify: `src/TuxGuitar.Mcp/Program.cs`, `src/TuxGuitar.Mcp/TuxGuitar.Mcp.csproj`, `src/TuxGuitar.Gp5/TuxGuitar.Gp5.csproj`
- Test: `tests/TuxGuitar.Mcp.Tests/McpSerializationTests.cs`

**Interfaces:**
- Consumes: `BeatDto`, `NoteDto` (`Dto/BeatDto.cs`), `TabTools` tool signatures (parameter types: `string`, `string?`, `int`, `int?`, `int[]`, `BeatDto[]`).
- Produces: `internal sealed partial class McpJsonContext : JsonSerializerContext` (source-generated); `public static class McpSerialization { public static JsonSerializerOptions Options { get; } }` (read-only options whose `TypeInfoResolver` is `McpJsonContext` combined with the SDK's own resolver `ModelContextProtocol.McpJsonUtilities.DefaultOptions.TypeInfoResolver`; naming policy camelCase, case-insensitive property matching, matching what the SDK defaults did for the existing tools).

- [ ] **Step 1: Write the failing test** `McpSerializationTests`:
  - `Options_ResolveEveryToolParameterType`: for each of `string`, `int`, `int?`, `int[]`, `BeatDto[]`, `bool?`, `JsonElement?`, `Options.GetTypeInfo(type)` does not throw.
  - `Options_DeserializeBeatsWithBendObject`: JSON `[{"duration":"quarter","notes":[{"string":1,"fret":5,"bend":{"points":[{"position":0,"value":0},{"position":12,"value":4}]},"palmMute":true}]}]` deserializes through `McpSerialization.Options` to a `BeatDto[]` whose first note has `PalmMute == true`, `String == 1` and `Bend` of kind `Object`.
  - `Options_AreReadOnlyAndUseGeneratedMetadata`: `Options.IsReadOnly` is true, `Options.TypeInfoResolver` is not a `DefaultJsonTypeInfoResolver` instance, and `McpJsonContext.Default.GetTypeInfo(typeof(BeatDto[]))` is not null.
- [ ] **Step 2: Run** `dotnet test tests/TuxGuitar.Mcp.Tests --filter "FullyQualifiedName~McpSerialization"` -> FAIL (types missing).
- [ ] **Step 3: Implement** `McpJsonContext` with `[JsonSerializable]` for `string`, `int`, `int?`, `bool?`, `int[]`, `BeatDto`, `BeatDto[]`, `NoteDto`, `NoteDto[]`, `JsonElement`, `JsonElement?` and `[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]`. Implement `McpSerialization.Options` as above. Verify `McpJsonUtilities` is public in 2.4.0 and what its default options set (naming, case sensitivity, number handling) and copy those settings so existing tool behavior does not change; say what you found in the report.
- [ ] **Step 4: Register**: `.WithTools<TabTools>(McpSerialization.Options)` in `Program.cs`. In `TuxGuitar.Mcp.csproj` add `<IsAotCompatible>true</IsAotCompatible>` and `<JsonSerializerIsReflectionEnabledByDefault>false</JsonSerializerIsReflectionEnabledByDefault>` (so the JIT server used by the stdio tests also runs without reflection-based JSON, which approximates AOT in CI); add `<IsAotCompatible>true</IsAotCompatible>` to `TuxGuitar.Gp5.csproj`. Fix every trim or AOT analyzer warning in our own code without suppression pragmas where a code fix exists (for example the `System.Reflection` use in `TabTools.TuxguitarPing`: `Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()` is AOT-safe, keep it). If a warning comes from a dependency and cannot be fixed within reason, STOP and report instead of suppressing.
- [ ] **Step 5: Run** `dotnet build -c Release` (zero warnings) and the whole `dotnet test -c Release`; expect all existing tests green (in particular `McpSdkBehaviorTests` schema/required tests and the stdio tests, which now run the server with reflection-based JSON disabled) plus the three new tests PASS.

---

### Task 2: Tests can launch a native executable and assert the version

**Files:**
- Create: `tests/TuxGuitar.Mcp.Tests/ServerLauncher.cs`
- Modify: `tests/TuxGuitar.Mcp.Tests/StdioIntegrationTests.cs`
- Test: `tests/TuxGuitar.Mcp.Tests/ServerLauncherTests.cs`

**Interfaces:**
- Produces: `internal static class ServerLauncher { internal static (string Command, string[] Arguments) Resolve(string? exeOverride, string baseDirectory); }` and constants `ServerLauncher.ExeVariable = "TUXGUITAR_MCP_SERVER_EXE"`, `ServerLauncher.ExpectedVersionVariable = "TUXGUITAR_MCP_EXPECTED_VERSION"`.
- Behavior: with a non-empty `exeOverride` it returns `(exeOverride, [])` and throws `FileNotFoundException` naming the path when the file does not exist; otherwise `("dotnet", [<baseDirectory>/TuxGuitar.Mcp.dll])`, throwing `FileNotFoundException` when the dll is missing.

- [ ] **Step 1: Write failing tests** `ServerLauncherTests`: `Resolve_NoOverride_UsesDotnetAndDll` (temp directory with a dummy `TuxGuitar.Mcp.dll` gives `("dotnet", [thatPath])`), `Resolve_Override_UsesExecutable` (dummy file path returned with empty arguments), `Resolve_MissingOverride_Throws` (message contains the path), `Resolve_MissingDll_Throws`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ServerLauncher"` -> FAIL.
- [ ] **Step 3: Implement** `ServerLauncher`; make `StdioIntegrationTests.InitializeAsync` use it (reads `ExeVariable` from the environment, passes `AppContext.BaseDirectory`); add to `Ping_ReturnsOk`: when `ExpectedVersionVariable` is set, `Assert.Equal("ok " + expected, Text(result))`.
- [ ] **Step 4: Run** the new filter and `--filter "FullyQualifiedName~StdioIntegration"` -> PASS (variables unset, so the old path is used).

---

### Task 3: Packaging script, license notice, `.gitattributes`

**Files:**
- Create: `scripts/package.sh`, `packaging/NOTICE.txt`, `.gitattributes`

**Interfaces:**
- Produces: `scripts/package.sh <mode> <rid> <version> <publish-dir> <out-dir>` where `mode` is `native` or `portable` (for `portable`, `rid` is the literal `portable`). It builds the staging folder `tuxguitar-mcp-v<version>-<rid>/`, copies the executable (`native`: the single file `TuxGuitar.Mcp` or `TuxGuitar.Mcp.exe` from `<publish-dir>`, nothing else; `portable`: every file of `<publish-dir>`), adds `LICENSE` (repo root), `LICENSE-LGPL-3.0` (copy of `src/TuxGuitar.Gp5/LICENSE`) and `NOTICE.txt` (copy of `packaging/NOTICE.txt`), then creates `<out-dir>/tuxguitar-mcp-v<version>-<rid>.zip` for rid starting with `win` or for `portable`, and `.tar.gz` otherwise. Prints the archive path on the last line. Exits non-zero with a one-line message on missing inputs. It resolves repo-root files relative to its own location, so it works from any working directory.
- `packaging/NOTICE.txt` content (English, no em-dash, plain text): the executable is a combined work of the MIT-licensed server and the LGPL-3.0-only library `TuxGuitar.Gp5` (a port of parts of PyGuitarPro 0.11); complete corresponding source is the repository https://github.com/CoffeeNova/tuxguitar-mcp at the tag named in the release; you may rebuild the executable with a modified `TuxGuitar.Gp5` using `dotnet publish src/TuxGuitar.Mcp -c Release -r <rid> -p:PublishAot=true`; the portable archive keeps `TuxGuitar.Gp5.dll` as a separate replaceable assembly; both license texts are included; third-party NuGet packages carry their own licenses.
- `.gitattributes` content: `*.gp5 binary`.

- [ ] **Step 1: Write the failing check** as a runnable verification (no xUnit; Bash): create a fake publish dir in the scratchpad with files `TuxGuitar.Mcp` (mode 755) and a decoy `TuxGuitar.Mcp.pdb`, run `bash scripts/package.sh native linux-x64 9.9.9 <fake> <out>` -> FAIL (script missing).
- [ ] **Step 2: Implement** the script and the two text files.
- [ ] **Step 3: Run** the check again and assert: the archive `tuxguitar-mcp-v9.9.9-linux-x64.tar.gz` exists; `tar -tzvf` lists `tuxguitar-mcp-v9.9.9-linux-x64/TuxGuitar.Mcp` with mode `-rwxr-xr-x`, the three license files, and no `.pdb`; repeat with rid `win-x64` and a fake `TuxGuitar.Mcp.exe` and assert the `.zip` lists the same four entries (use whichever of `7z l`, `unzip -l` or `pwsh` `Expand-Archive` is available locally); repeat `portable` with two fake files and assert both are listed plus the licenses; run the script with a missing publish dir and assert a non-zero exit and a one-line message.
- [ ] **Step 4: Run** the hygiene checks: no em-dash in the new files, the script has LF line endings only if `.editorconfig` allows (it requires CRLF for all files; Bash scripts with CRLF break on Linux, so add an `.editorconfig` section `[*.sh]` with `end_of_line = lf` and a matching line `*.sh text eol=lf` in `.gitattributes`, and write the script with LF).

---

### Task 4: The workflow

**Files:**
- Create: `.github/workflows/release.yml`

**Interfaces:**
- Consumes: `scripts/package.sh` (Task 3), `ServerLauncher` variables (Task 2), the AOT-ready server (Task 1).

- [ ] **Step 1: Write the workflow** exactly per the spec section "Workflow" and the Global Constraints:
  - `build` job, matrix `include` with fields `os`, `rid`; `fail-fast: true`; `runs-on: ${{ matrix.os }}`; steps: checkout, setup-dotnet (`10.0.x`), compute version into the job env (`VERSION=1.0.${{ github.run_number }}`), on Linux install `clang` and `zlib1g-dev` if `clang` is missing, `dotnet build -c Release -p:Version=$VERSION`, `dotnet test -c Release --no-build`, `dotnet publish src/TuxGuitar.Mcp -c Release -r ${{ matrix.rid }} -p:PublishAot=true -p:Version=$VERSION -o publish`, smoke test (`dotnet test tests/TuxGuitar.Mcp.Tests -c Release --no-build --filter "FullyQualifiedName~StdioIntegration"` with `TUXGUITAR_MCP_SERVER_EXE` set to the absolute path of the published executable and `TUXGUITAR_MCP_EXPECTED_VERSION` set to `$VERSION`), `bash scripts/package.sh native ${{ matrix.rid }} $VERSION publish dist`, `actions/upload-artifact` of `dist/*` named `package-${{ matrix.rid }}`. All `run` steps use `shell: bash`.
  - `portable` job on `ubuntu-latest`: checkout, setup-dotnet, `dotnet publish src/TuxGuitar.Mcp -c Release -p:Version=$VERSION -o publish-portable`, `bash scripts/package.sh portable portable $VERSION publish-portable dist`, upload `package-portable`.
  - `release` job: `needs: [build, portable]`, `if: github.event_name == 'push' || inputs.publish`, `permissions: contents: write`, downloads all `package-*` artifacts with `merge-multiple: true` into `dist`, then one `gh release create "v$VERSION" dist/* --target "$GITHUB_SHA" --title "v$VERSION" --generate-notes` with `GH_TOKEN: ${{ github.token }}`.
  - The version value must be identical in all three jobs (same expression `1.0.${{ github.run_number }}`).
- [ ] **Step 2: Validate** the YAML locally: parse it with a throwaway scratchpad script (Python `yaml` if available, otherwise `gh`-free alternatives such as `pwsh` `ConvertFrom-Yaml` if the module exists); if no parser is available, state that the first CI run is the validation. Check indentation (2 spaces per `.editorconfig`), that `paths-ignore` is valid only under `push`, and that every `needs`/`if` expression is syntactically plausible.
- [ ] **Step 3: Hygiene**: no em-dash, CRLF line endings per `.editorconfig` for the YAML file (Actions accepts CRLF).

---

### Task 5: Documentation

**Files:**
- Modify: `README.md`, `AGENTS.md`

- [ ] **Step 1: README**: add "Install from a release" (download the archive for your OS from the Releases page, extract, register the executable path in the OpenCode snippet; portable zip variant with `dotnet`), mention the version scheme `v1.0.<run>`, add a macOS note (hypothesis, unverified: a downloaded unsigned binary may need `xattr -d com.apple.quarantine <file>`), and update "License and provenance": the native executables are a combined work of the MIT server and the LGPL-3.0 library, source is this repository at the release tag, the portable archive keeps the library as a separate DLL (point to `NOTICE.txt`). Keep "Build from source" and add the AOT command `dotnet publish src/TuxGuitar.Mcp -c Release -r <rid> -p:PublishAot=true` with a note that it needs the platform C++ toolchain.
- [ ] **Step 2: AGENTS.md**: add a "CI and release" section (workflow file, the three jobs, version scheme, env variables for the stdio tests, `PublishAot` is command-line only, packaging script, how to dry run with `gh workflow run release.yml` on `main`).
- [ ] **Step 3: Hygiene** checks (no em-dash, CRLF, no hard wrapping).

---

### Task 6: Activate and verify (requires the user's confirmation)

This task pushes to `main` and therefore creates the first release. Stop and ask the user before Step 2.

- [ ] **Step 1: Local verification**: `dotnet build -c Release` (0 warnings), `dotnet test -c Release` (all green), Task 3 packaging checks pass, hygiene checks pass, no local paths or personal data in the new files. Report the results and ask the user to confirm commit and push, and the `gh auth refresh -s workflow` step.
- [ ] **Step 2 (after confirmation)**: run `gh auth refresh -h github.com -s workflow` (interactive device code for the user), commit with a Conventional Commits message (`ci: Add build and release pipeline with Native AOT executables`, bulleted body in past tense, no test counts), push `main`.
- [ ] **Step 3: Watch** the run (`gh run watch`, then `gh run view --log-failed` on failure). On a failing leg, fix and push again (each push to `main` is another run; nothing is released until all legs pass). If an AOT warning or runtime failure cannot be fixed with source-generated JSON within reason, stop and ask the user whether to switch to the self-contained single-file fallback (spec approach 3).
- [ ] **Step 4: Verify the release**: `gh release view v1.0.<n>` lists exactly four assets with the names from the Global Constraints; download the `win-x64` zip into the scratchpad, extract it, run `TUXGUITAR_MCP_SERVER_EXE=<extracted exe> TUXGUITAR_MCP_EXPECTED_VERSION=1.0.<n>` with `dotnet test tests/TuxGuitar.Mcp.Tests -c Release --filter "FullyQualifiedName~StdioIntegration"`, expect PASS; report asset sizes. Also check that a docs-only push does not start a run (only if the user agrees to such a push).
