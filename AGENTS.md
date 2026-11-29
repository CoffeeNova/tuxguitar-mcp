# AGENTS.md

Starting point for AI agents working in this repository.

## What this is

A .NET 10 stdio MCP server that lets an AI agent build guitar and bass tabs in memory (JSON beats or an alphaTex subset) and save them as Guitar Pro 5 (`.gp5`) files that TuxGuitar opens. TuxGuitar is only the viewer. No Java, Node.js or running TuxGuitar is involved.

## Layout

- `src/TuxGuitar.Gp5`: LGPL-3.0-only library. Song model (`Model/`), validating `SongEditor` (`Editing/`), alphaTex subset parser and serializer (`Tex/`), GP5 writer ported from PyGuitarPro 0.11 and save preparation (`Writing/`). No MCP dependency.
- `src/TuxGuitar.Mcp`: MIT. Thin MCP host: `Program.cs`, `SessionState`, `Tools/TabTools.cs` (one method per tool), `Dto/` (JSON beat mapping), `ToolDescriptions.cs`.
- `tests/TuxGuitar.Gp5.Tests`, `tests/TuxGuitar.Mcp.Tests`: xUnit. `tests/fixtures`: golden `.gp5` files generated with PyGuitarPro (see `tests/fixtures/README.md`).
- `.github/workflows/release.yml`, `scripts/package.sh`, `packaging/NOTICE.txt`: build and release pipeline (see "CI and release").
- `docs/`: `alphatex-subset.md` (add_tex syntax), `gp5-notes.md` (format notes), `superpowers/specs` (design, the binding authority), `superpowers/plans` (implementation plan).

Read `docs/superpowers/specs/2026-11-29-tuxguitar-mcp-design.md` before changing behavior. `README.md` has the tool table and the OpenCode registration snippet.

## Commands

- Build: `dotnet build` (use `-c Release` for the server you register in a client).
- Test: `dotnet test`. The stdio integration tests start the built server as a child process and save `tuxguitar-mcp-acceptance.gp5` in the system temp folder.
- Warnings are errors (`TreatWarningsAsErrors`). Keep the build and the test output free of warnings.

## CI and release

- `.github/workflows/release.yml` runs on every push to `main` except Markdown-only and `docs/`-only changes, and on manual dispatch. Jobs: `build` (matrix `windows-latest` win-x64, `ubuntu-latest` linux-x64, `macos-latest` osx-arm64: build, test, Native AOT publish, smoke test of the published executable, package), `portable` (framework-dependent zip), `release` (needs both, publishes all archives in one `gh release create` call).
- Version is `1.0.<github.run_number>`, passed as `-p:Version`; the tag is `v<version>`. `tuxguitar_ping` reports that version.
- `PublishAot` and `InvariantGlobalization` are passed on the publish command line only, never set in a csproj, so normal builds and tests stay on the JIT runtime. `IsAotCompatible` is set on both projects so trim and AOT analyzers run on every build. The server runs with reflection-based JSON disabled and binds tool arguments through the source-generated `McpJsonContext`; add every new tool parameter type to that context.
- The stdio tests start `dotnet TuxGuitar.Mcp.dll` by default. With `TUXGUITAR_MCP_SERVER_EXE` set they start that executable instead, and with `TUXGUITAR_MCP_EXPECTED_VERSION` set the ping test asserts the exact version. CI uses both against the published native executable.
- `scripts/package.sh` is Bash with LF line endings (see `.editorconfig`). Native archives contain only the executable plus `LICENSE`, `LICENSE-LGPL-3.0`, `LICENSE-GPL-3.0` (from `packaging/`) and `NOTICE.txt`.
- Dry run without publishing: `gh workflow run release.yml --ref main` (the `publish` input defaults to false). Linting the workflow locally: `actionlint`.
- Pushing workflow files needs a GitHub token with the `workflow` scope (`gh auth refresh -s workflow`).

## Rules

- `.editorconfig` is binding: UTF-8 without BOM, CRLF, final newline, 4 spaces for code, 2 for csproj, props, slnx, json, yml.
- English only in code, comments and docs. No em-dash character anywhere. Markdown is not hard-wrapped (one paragraph per line).
- No Python, Java or Node.js in committed code. The fixture generator script is intentionally not in the repo; `tests/fixtures/README.md` describes how to regenerate the fixtures.
- Every file ported from PyGuitarPro starts with a comment naming the source file, e.g. `// Ported from PyGuitarPro 0.11 guitarpro/gp5.py (LGPL-3.0-only).`. Keep `src/TuxGuitar.Gp5` LGPL-3.0-only and `src/TuxGuitar.Mcp` plus `tests/` MIT.
- stdout belongs to the MCP protocol. All logging goes to stderr. Never use `Console.Write*` in `src/`.

## Invariants to preserve

- Every editing call is atomic: it works on `Song.DeepClone()` and swaps the result in only on success. A failed call changes nothing.
- Errors that reach the agent are `ModelContextProtocol.McpException` with a one-line message naming the bad value and the allowed range. Other exception types are replaced by a generic message by the SDK, so tools must map them (`SongEditException`, I/O errors).
- Overfull measures are errors, underfull measures are warnings, padding with rests happens only at save time and never mutates the in-memory song.
- Tie frets are resolved from the previous note on the same string. The save step re-checks ties after padding.
- A writer change is verified by the golden tests (byte equality with PyGuitarPro output). Do not edit a fixture to match C# output; investigate the mismatch against `guitarpro/gp5.py` instead.
- The bend unit is a quarter tone (full step = 4); the file stores position*5 and value*25.

## Known gaps

See "Known limitations" in `README.md` (no `load_song`, state lost on restart, TuxGuitar does not show the double bar flag, the circled note of the acceptance tab has no GP5 equivalent).
