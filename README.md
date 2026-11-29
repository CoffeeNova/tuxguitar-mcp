# tuxguitar-mcp

A stdio [MCP](https://modelcontextprotocol.io) server written in C# that lets an AI agent write guitar and bass tabs and save them as Guitar Pro 5 (`.gp5`) files. TuxGuitar is only the viewer and printer: there is no Java, no Node.js and no running TuxGuitar involved. The song lives in memory and is written to disk only by `save_song`.

The main input is `add_tex`, a compact text format based on a subset of [alphaTex](https://alphatab.net/docs/alphatex/introduction), so an agent can enter a measure in a few tokens. Beyond the basic notes it supports ties, rests, vibrato, multi-point bends, hammer-on and pull-off, tuplets, dotted notes, and the usual effects (palm mute, tremolo picking, dead and ghost notes, slides, let ring, staccato, harmonics).

## Requirements

- A release download needs nothing else for the native executables. Building from source and the portable archive need the .NET 10 SDK or runtime (the projects target `net10.0`).
- TuxGuitar (or any other GP5 reader) to open the result.

## Install from a release

Every push to `main` that changes more than Markdown files and `docs/` publishes a [GitHub release](https://github.com/CoffeeNova/tuxguitar-mcp/releases) named `v1.0.<run number>`, provided the build and the tests pass on all three systems. If several pushes arrive in quick succession, GitHub queues only one pending run, so some intermediate pushes can end without a release of their own. Pick the archive for your system:

| Archive | Contents |
| --- | --- |
| `tuxguitar-mcp-v<version>-win-x64.zip` | Native executable `TuxGuitar.Mcp.exe` for Windows x64. |
| `tuxguitar-mcp-v<version>-linux-x64.tar.gz` | Native executable `TuxGuitar.Mcp` for Linux x64. |
| `tuxguitar-mcp-v<version>-osx-arm64.tar.gz` | Native executable `TuxGuitar.Mcp` for Apple Silicon Macs. |
| `tuxguitar-mcp-v<version>-portable.zip` | Framework-dependent build for any system with the .NET 10 runtime: `dotnet TuxGuitar.Mcp.dll`. |

Extract the archive anywhere and register the executable (see below). The native executables are built with Native AOT, so they need no .NET installation. The Linux executable is built on the `ubuntu-latest` runner, so expect it to need a glibc at least as new as that image provides and not to run on musl systems such as Alpine (an expectation from how native binaries are linked, not tested). The version shown by `tuxguitar_ping` is the release version.

On macOS a downloaded binary may be blocked by Gatekeeper because it is not signed or notarized. If that happens, remove the quarantine flag with `xattr -d com.apple.quarantine TuxGuitar.Mcp`. This is a hypothesis from how macOS treats downloaded files and has not been verified on a release build.

## Build

```powershell
dotnet build -c Release
```

The server is `src\TuxGuitar.Mcp\bin\Release\net10.0\TuxGuitar.Mcp.dll`. Run the tests with `dotnet test`.

To build the native executable yourself (what the release pipeline does), publish with Native AOT for your platform. This needs the platform C++ toolchain (Visual Studio C++ build tools on Windows, `clang` and `zlib1g-dev` on Linux, Xcode command line tools on macOS):

```powershell
dotnet publish src/TuxGuitar.Mcp -c Release -r win-x64 -p:PublishAot=true -p:InvariantGlobalization=true -o publish
```

Replace `win-x64` with `linux-x64` or `osx-arm64` as needed. `PublishAot` is passed on the command line on purpose, so regular builds and tests stay on the normal runtime.

## Register in OpenCode

Add the server to your OpenCode config. With a native executable from a release (replace the path):

```json
{
  "mcp": {
    "tuxguitar": {
      "type": "local",
      "command": ["C:\\tools\\tuxguitar-mcp\\TuxGuitar.Mcp.exe"],
      "environment": {},
      "enabled": true
    }
  }
}
```

When running from a source checkout, use the dll instead (replace `<repo>` with the path of this repository):

```json
{
  "mcp": {
    "tuxguitar": {
      "type": "local",
      "command": ["dotnet", "<repo>\\src\\TuxGuitar.Mcp\\bin\\Release\\net10.0\\TuxGuitar.Mcp.dll"],
      "environment": {},
      "enabled": true
    }
  }
}
```

Any other MCP client works the same way: start the executable (or `dotnet <path to TuxGuitar.Mcp.dll>`) and talk MCP over stdin and stdout. All logging goes to stderr.

## Tools

| Tool | Arguments | Response |
| --- | --- | --- |
| `new_song` | `title?`, `artist?` | `ok`. Discards the current song. The new song has no tracks and no measures. |
| `set_song_info` | `title?`, `artist?` | `ok`. Omitted values stay unchanged. |
| `get_song` | none | Compact JSON: title, artist, tracks (id, name, tuning, `tex`) and measure headers (index, ts, tempo, doubleBar). `tex` uses the `add_tex` syntax, so it can be fed back into `add_tex`. |
| `save_song` | `path` | `written: <path>`, plus a `padded:` line when rests were added. Creates the parent folder. Overwrites an existing file and adds no extension, so use a `.gp5` name. Needs at least one track and one measure. |
| `create_track` | `name`, `tuning` (MIDI pitches, string 1 first) | `track-N` |
| `list_tracks` | none | Compact JSON list of id, name, tuning. |
| `set_tuning` | `track_id`, `tuning` | `ok`. Fails if existing notes would fall outside the new string count. |
| `add_measure` | `time_signature` (`[n, d]`), `tempo?` | The new measure index. Without `tempo` the previous measure's tempo is inherited (120 for the first). |
| `set_tempo` | `measure_index`, `bpm` | `ok` |
| `set_time_signature` | `measure_index`, `time_signature` | `ok`, plus a warning when an existing measure becomes overfull. |
| `add_beats` | `track_id`, `measure_index`, `beats` (JSON, see the tool description) | `added: N` plus warnings |
| `add_tex` | `track_id`, `start_measure`, `text` | `added: N beats in measures A..B`, a `created measures:` line when bars were appended, and warnings |
| `clear_measure` | `track_id`, `measure_index` | `ok` |
| `tuxguitar_ping` | none | `ok <version>`. Only checks that the server runs. |

Measure indices are 0-based. Measures are song-wide: every track has one measure per index, so creating a measure for one track gives the other tracks an empty measure.

### Validation

- A failing call changes nothing.
- A measure that would become longer than its time signature is an error. A measure that stays shorter is a success with a warning (`measure M of track-N is short by ...`).
- `save_song` fails if any measure is overfull, or if a tie no longer has a note to continue (for example after `clear_measure` on an earlier measure) or its fret differs from the note it continues. The error lists every broken tie. Underfull and empty measures are padded with rests in the written file only, and the response lists them.
- A tie (`-.3`) continues the most recent earlier note on that string (beats that use only other strings are skipped, across barlines too). If that most recent beat is a rest, or there is none, it is an error. The fret is copied from the note it continues.

## `add_tex` quick reference

```
\ts (4 4) 7.2{b (0 4)} -.2{b (4 4)} (5.3 5.4) r |
:2 3.4{d} :4 -.4
```

Two bars. The first is 4/4 with a note that bends up a full step, a tied note that holds the bend, a chord and a quarter rest. The second has a dotted half note on string 4 followed by a tied quarter.

- Bars are separated by `|`. The first bar goes into `start_measure`. Bars past the end of the song are created automatically and inherit time signature and tempo from the previous measure.
- A note is `fret.string`, a chord is `(fret.string fret.string)`, a rest is `r`, a tie is `-.string`.
- Durations are sticky: `:1 :2 :4 :8 :16 :32 :64` (default `:4` at the start of each call). A beat can override its own duration with a suffix (`5.2.8`). `*N` repeats a beat.
- Properties go in `{}` directly after the note or the duration, with no space: `5.3{v}` works, `5.3 {v}` is rejected.
- Bar metadata at the start of a bar: `\ts (n d)`, `\tempo bpm`, `\db` (double bar flag, an extension).

The full reference with one example per construct is in [docs/alphatex-subset.md](docs/alphatex-subset.md). Notes on the file format are in [docs/gp5-notes.md](docs/gp5-notes.md).

### Known behaviors

- The SDK prefixes tool errors on the client with `An error occurred invoking '<tool>': `, followed by the editor message. Check for the message text, not for equality with the bare message.
- The song is kept in memory only. Restarting the server loses it, so save before you stop.

## License and provenance

- `src/TuxGuitar.Gp5` (song model, GP5 writer, alphaTex subset parser) is licensed `LGPL-3.0-only`. The writer is a close port of the GP5 writer in [PyGuitarPro](https://github.com/Perlence/PyGuitarPro) 0.11 (`LGPL-3.0-only`), and every ported file names its source file in a header comment. The license text is in `src/TuxGuitar.Gp5/LICENSE`.
- `src/TuxGuitar.Mcp` (the MCP host and tools) and `tests/` are licensed under the MIT license (see `LICENSE`). In a source build and in the portable archive the server uses the Gp5 library as a separate assembly (`TuxGuitar.Gp5.dll`).
- The native executables compile the server and the Gp5 library into one binary, so they are a combined work of MIT and LGPL-3.0 code. The complete corresponding source is this repository at the release tag, and you can rebuild the executable with a modified library as described above. Each archive contains `LICENSE`, `LICENSE-LGPL-3.0`, `LICENSE-GPL-3.0` (the LGPL requires the GPL text to accompany a combined work) and `NOTICE.txt`. This is a statement of how the project is distributed, not legal advice. If you need the library to stay a separate replaceable file, use the portable archive.
- The tool surface follows the reference project [tuxguitar-claude-mcp](https://github.com/feroxiphone-bot/tuxguitar-claude-mcp), which is MIT licensed. No code was copied from it.
- The golden files in `tests/fixtures` are test data generated with PyGuitarPro 0.11. How they were produced is described in [tests/fixtures/README.md](tests/fixtures/README.md).

## Known limitations

- TuxGuitar does not show the double bar flag (`\db`). Its GP5 reader ignores that header bit, so the flag is written to the file but you will not see the line in TuxGuitar. Other readers may show it.
- The acceptance song has a circled note (measure 19) in the original tab. GP5 has no equivalent, so it is written as a plain note with vibrato.
- There is no `load_song`: existing `.gp5` files cannot be read back or edited.
- State is lost when the server restarts.
- Every track uses MIDI program 25 (steel guitar), including bass. This affects playback only.
- Frets up to 30 are accepted while the track header advertises 24 frets. TuxGuitar ignores that field. Other readers are unverified.
- Only GP5 output. No GP3, GP4 or Guitar Pro 7 files, no playback, no PDF export.
