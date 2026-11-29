# AGENTS.md

Starting point for AI agents working in this repository.

## What this is

A .NET 10 stdio MCP server that lets an AI agent build guitar and bass tabs in memory (JSON beats or an alphaTex subset) and save them as Guitar Pro 5 (`.gp5`) files that TuxGuitar opens. TuxGuitar is only the viewer. No Java, Node.js or running TuxGuitar is involved.

## Layout

- `src/TuxGuitar.Gp5`: LGPL-3.0-only library. Song model (`Model/`), validating `SongEditor` (`Editing/`), alphaTex subset parser and serializer (`Tex/`), GP5 writer ported from PyGuitarPro 0.11 and save preparation (`Writing/`). No MCP dependency.
- `src/TuxGuitar.Mcp`: MIT. Thin MCP host: `Program.cs`, `SessionState`, `Tools/TabTools.cs` (one method per tool), `Dto/` (JSON beat mapping), `ToolDescriptions.cs`.
- `tests/TuxGuitar.Gp5.Tests`, `tests/TuxGuitar.Mcp.Tests`: xUnit. `tests/fixtures`: golden `.gp5` files generated with PyGuitarPro (see `tests/fixtures/README.md`).
- `docs/`: `alphatex-subset.md` (add_tex syntax), `gp5-notes.md` (format notes), `superpowers/specs` (design, the binding authority), `superpowers/plans` (implementation plan).

Read `docs/superpowers/specs/2026-11-29-tuxguitar-mcp-design.md` before changing behavior. `README.md` has the tool table and the OpenCode registration snippet.

## Commands

- Build: `dotnet build` (use `-c Release` for the server you register in a client).
- Test: `dotnet test`. The stdio integration tests start the built server as a child process and save `tuxguitar-mcp-acceptance.gp5` in the system temp folder.
- Warnings are errors (`TreatWarningsAsErrors`). Keep the build and the test output free of warnings.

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
