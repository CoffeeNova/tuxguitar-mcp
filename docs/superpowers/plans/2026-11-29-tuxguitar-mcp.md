# tuxguitar-mcp Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A .NET stdio MCP server that lets an AI agent build guitar/bass tabs in memory (JSON beats or an alphaTex subset) and save them as `.gp5` files that TuxGuitar opens.

**Architecture:** `TuxGuitar.Gp5` (LGPL-3.0) holds the song model, the validating `SongEditor`, the alphaTex subset parser/serializer and a GP5 writer ported from PyGuitarPro 0.11. `TuxGuitar.Mcp` (MIT) is a thin MCP host that maps tool calls to `SongEditor`. Writer correctness is pinned by golden `.gp5` files generated once with PyGuitarPro.

**Tech Stack:** .NET 10 (`net10.0`), C# latest, `ModelContextProtocol` 2.4.0, `Microsoft.Extensions.Hosting`, xUnit. Python + PyGuitarPro only in throwaway scripts outside the repo.

**Spec:** `docs/superpowers/specs/2026-11-29-tuxguitar-mcp-design.md` (read it before any task; section names below refer to it).

## Global Constraints

- Target `net10.0` for all projects. Nullable enabled, implicit usings, `TreatWarningsAsErrors=true`.
- `src/TuxGuitar.Gp5` is `LGPL-3.0-only`; every file ported from PyGuitarPro starts with a comment naming the source file, e.g. `// Ported from PyGuitarPro 0.11 guitarpro/gp5.py (LGPL-3.0-only).`. `src/TuxGuitar.Mcp` and `tests/` are MIT.
- English only in code, comments, docs. No em-dashes anywhere. Markdown is never hard-wrapped.
- Do not commit. Do not create branches. (User policy; no commit steps in this plan.)
- No Python, Java or Node.js in committed code or at runtime. Python scripts live in the session scratchpad directory, never in the repo, and run with `py -I`.
- All logging goes to stderr; stdout belongs to the MCP protocol.
- Errors that reach the agent are `ModelContextProtocol.McpException` (other exception types are replaced by a generic message by the SDK, see `McpServerImpl.cs:1762-1774` in the SDK repo).
- GP5 strings are UTF-8. Version string `FICHIER GUITAR PRO v5.10`.
- Bend model: position 0..12, value 0..12 in quarter tones (full step = 4); file = position*5, value*25.
- PyGuitarPro source: the installed `guitarpro` package in the Python `site-packages` directory. TuxGuitar source: `<tuxguitar-src>\common\TuxGuitar-gtp\src\app\tuxguitar\io\gtp\` (`<tuxguitar-src>` is a checkout of the TuxGuitar sources).

## Review Focus

- A tie at the very first beat of a track, or a tie whose previous beat on that string is a rest or a different string: expect a clear error, not a tie to some older note. Test in Task 3 (`AddBeats_TieAfterRest_Throws`).
- Non-ASCII text (Cyrillic title, artist, track name) and a track name longer than 40 UTF-8 bytes: expect correct round-trip and an error for overlong names. Tests in Task 2 (`CreateTrack_NameOver40Utf8Bytes_Throws`) and Task 6 golden `utf8-info`.
- `add_tex` that fails in bar 5 of 8: expect nothing applied, including no auto-created measures. Test in Task 5 (`AddTex_ErrorInLaterBar_LeavesSongUnchanged`).
- `set_time_signature` shrinking a measure that already has beats, then `save_song`: expect a warning on the first call and a save error listing the measure. Tests in Task 2 and Task 7.
- Padding a measure whose remaining length is not expressible by plain/dotted durations (left over from a tuplet): expect a save error naming track and measure, not a corrupt file. Test in Task 7 (`Prepare_UnpaddableRemainder_Throws`).

---

### Task 1: Solution scaffold and exact durations

**Files:**
- Create: `.editorconfig`, `.gitignore`, `Directory.Build.props`, `tuxguitar-mcp.slnx` (or `.sln` if the SDK does not create `.slnx` by default)
- Create: `src/TuxGuitar.Gp5/TuxGuitar.Gp5.csproj`, `src/TuxGuitar.Gp5/LICENSE` (full LGPL-3.0 text copied from `...\site-packages\pyguitarpro-0.11.dist-info\licenses\LICENSE`)
- Create: `src/TuxGuitar.Mcp/TuxGuitar.Mcp.csproj` (console app, assembly name `TuxGuitar.Mcp`)
- Create: `tests/TuxGuitar.Gp5.Tests/TuxGuitar.Gp5.Tests.csproj`, `tests/TuxGuitar.Mcp.Tests/TuxGuitar.Mcp.Tests.csproj`
- Create: `LICENSE` (MIT, `Copyright (c) 2026 CoffeeNova`)
- Create: `src/TuxGuitar.Gp5/Model/Fraction.cs`, `src/TuxGuitar.Gp5/Model/Duration.cs`
- Test: `tests/TuxGuitar.Gp5.Tests/Model/DurationTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct Fraction(long Numerator, long Denominator) : IComparable<Fraction>`; always normalized (gcd, positive denominator); `static Fraction Zero`; operators `+ - *`, `<`, `>`, `<=`, `>=`; `override string ToString()` -> `"3/8"`.
  - `enum DurationValue { Whole = 1, Half = 2, Quarter = 4, Eighth = 8, Sixteenth = 16, ThirtySecond = 32, SixtyFourth = 64 }`
  - `readonly record struct Tuplet(int Enters, int Times)`; `static bool IsSupported(int enters, int times)` true only for (3,2) (5,4) (6,4) (7,4) (9,8) (10,8) (11,8) (12,8) (13,8).
  - `sealed record BeatDuration(DurationValue Value, bool Dotted = false, Tuplet? Tuplet = null)`; `Fraction Length` = (1/Value) * (Dotted ? 3/2 : 1) * (Tuplet is { } t ? t.Times/t.Enters : 1), in whole notes.
  - `readonly record struct TimeSignature(int Numerator, int Denominator)`; `Fraction Length` = Numerator/Denominator.

- [ ] **Step 1: Scaffold.** `.editorconfig`: root=true; `[*]` charset utf-8, end_of_line crlf, insert_final_newline true, trim_trailing_whitespace true, indent_style space, indent_size 4; `[*.{csproj,props,slnx,json,yml,yaml}]` indent_size 2; `[*.md]` trim_trailing_whitespace false. `Directory.Build.props`: `TargetFramework net10.0`, `Nullable enable`, `ImplicitUsings enable`, `LangVersion latest`, `TreatWarningsAsErrors true`. Mcp references Gp5; each test project references its project; Mcp.Tests also references Gp5. Packages: `ModelContextProtocol` 2.4.0 and `Microsoft.Extensions.Hosting` (latest 10.x) in Mcp; xUnit template defaults in tests.
- [ ] **Step 2: Write failing tests** in `DurationTests.cs`:
  - `Quarter_IsOneQuarter`: `new BeatDuration(DurationValue.Quarter).Length == new Fraction(1, 4)`
  - `DottedQuarter_IsThreeEighths`: `== new Fraction(3, 8)`
  - `EighthTriplet_IsOneTwelfth`: `new BeatDuration(DurationValue.Eighth, false, new Tuplet(3, 2)).Length == new Fraction(1, 12)`
  - `SixteenthSeptuplet_SevenFillAQuarter`: 7 x `(Sixteenth, Tuplet(7,4))` summed `== new Fraction(1, 4)`
  - `Fraction_Normalizes`: `new Fraction(2, 8) == new Fraction(1, 4)` (constructor or factory normalizes; pick one and use it consistently)
  - `Tuplet_IsSupported`: true for (3,2) and (13,8); false for (4,3) and (1,1)
  - `TimeSignature_ThreeFour_Length`: `new TimeSignature(3, 4).Length == new Fraction(3, 4)`
- [ ] **Step 3: Run** `dotnet test tests/TuxGuitar.Gp5.Tests` -> FAIL (types missing).
- [ ] **Step 4: Implement** `Fraction.cs`, `Duration.cs`. Normalize in a static `Fraction.Of(long n, long d)` factory and make the record constructor private-equivalent by convention (all code uses `Of`), or normalize in the primary constructor; either is fine, but equality must hold for equal values.
- [ ] **Step 5: Run** `dotnet build` (whole solution, zero warnings) and `dotnet test tests/TuxGuitar.Gp5.Tests` -> PASS.

---

### Task 2: Song model and structural editing

**Files:**
- Create: `src/TuxGuitar.Gp5/Model/Song.cs` (Song, MeasureHeader, Track, Measure, Beat, Note, BendPoint, HarmonicKind)
- Create: `src/TuxGuitar.Gp5/Editing/SongEditor.cs`, `src/TuxGuitar.Gp5/Editing/SongEditException.cs`, `src/TuxGuitar.Gp5/Editing/EditResult.cs`
- Test: `tests/TuxGuitar.Gp5.Tests/Editing/SongEditorStructureTests.cs`

**Interfaces:**
- Consumes: Task 1 types.
- Produces:
  - `sealed class Song { string Title; string Artist; List<MeasureHeader> Headers; List<Track> Tracks; Song DeepClone(); }`
  - `sealed class MeasureHeader { TimeSignature TimeSignature; int Tempo; bool DoubleBar; }`
  - `sealed class Track { string Id; string Name; IReadOnlyList<int> Tuning; List<Measure> Measures; }` (one `Measure` per header, always kept in sync)
  - `sealed class Measure { List<Beat> Beats; Fraction Filled { get; } }`
  - `sealed class Beat { BeatDuration Duration; List<Note> Notes; bool IsRest => Notes.Count == 0; int? TempoChange; }` (`TempoChange` is set only by save preparation, Task 7)
  - `sealed class Note { int String; int Fret; bool Tie; bool Vibrato; bool Hammer; bool PalmMute; int? TremoloPicking; bool Dead; bool Ghost; bool Slide; bool LetRing; bool Staccato; HarmonicKind Harmonic; IReadOnlyList<BendPoint>? Bend; }` (`TremoloPicking` is the GP5 value 1=eighth, 2=16th, 3=32nd; `enum HarmonicKind { None, Natural, Artificial }`; `readonly record struct BendPoint(int Position, int Value)`)
  - `sealed class SongEditException(string message) : Exception(message)`
  - `sealed record EditResult(int Added, IReadOnlyList<string> Warnings, IReadOnlyList<int> CreatedMeasures)`
  - `sealed class SongEditor` with `Song Song { get; }` and:
    - `void NewSong(string? title, string? artist)`
    - `void SetSongInfo(string? title, string? artist)` (null = unchanged)
    - `string CreateTrack(string name, IReadOnlyList<int> tuning)` returns `track-N` (N = count after add); new track gets an empty `Measure` per existing header
    - `void SetTuning(string trackId, IReadOnlyList<int> tuning)`
    - `int AddMeasure(TimeSignature ts, int? tempo)` returns new index; tempo default = previous header's tempo, or 120 for the first
    - `void SetTempo(int measureIndex, int bpm)`
    - `IReadOnlyList<string> SetTimeSignature(int measureIndex, TimeSignature ts)` returns warnings
    - `void ClearMeasure(string trackId, int measureIndex)`
    - `Track GetTrack(string trackId)` (throws `SongEditException` for unknown id)
- Validation values (all throw `SongEditException` with a one-line message naming the bad value and the allowed range): tuning length 1..7, each pitch 0..127; track name UTF-8 byte length <= 40; time signature numerator 1..32, denominator in {1,2,4,8,16,32}; tempo 1..1000 (builder may narrow; GP5 stores I32); measure index in 0..count-1; `SetTuning` with fewer strings than a string used by an existing note in that track.

- [ ] **Step 1: Write failing tests** (one per rule, names describe the case):
  - `NewSong_ResetsState`: after CreateTrack + AddMeasure, `NewSong("T", "A")` -> 0 tracks, 0 headers, Title "T".
  - `CreateTrack_ReturnsSequentialIds`: "track-1", "track-2".
  - `CreateTrack_AfterMeasures_GetsEmptyMeasures`: 3 headers then CreateTrack -> track has 3 measures.
  - `AddMeasure_AddsToAllTracks`: 2 tracks, AddMeasure -> both have 1 measure.
  - `AddMeasure_InheritsTempo`: AddMeasure(4/4, 96) then AddMeasure(4/4, null) -> second tempo 96; first ever without tempo -> 120.
  - `CreateTrack_TuningOf8Strings_Throws`, `CreateTrack_PitchOver127_Throws`, `CreateTrack_NameOver40Utf8Bytes_Throws` (21 Cyrillic letters = 42 bytes), `CreateTrack_Name20CyrillicLetters_Ok` (40 bytes).
  - `UnknownTrack_Throws` with message containing the id; `UnknownMeasure_Throws` with message containing the valid range.
  - `SetTimeSignature_MakingMeasureOverfull_Warns`: requires beats, so this test is added in Task 3 (listed there).
  - `SetTuning_DroppingUsedString_Throws`: also needs beats; added in Task 3.
  - `DeepClone_IsIndependent`: mutate clone's track name and a note fret; original unchanged.
- [ ] **Step 2: Run** `dotnet test tests/TuxGuitar.Gp5.Tests --filter FullyQualifiedName~SongEditorStructure` -> FAIL.
- [ ] **Step 3: Implement** model and these editor methods.
- [ ] **Step 4: Run** the same filter -> PASS.

---

### Task 3: Adding beats with full validation

**Files:**
- Modify: `src/TuxGuitar.Gp5/Editing/SongEditor.cs`
- Create: `src/TuxGuitar.Gp5/Editing/BeatValidator.cs`
- Test: `tests/TuxGuitar.Gp5.Tests/Editing/AddBeatsTests.cs`

**Interfaces:**
- Consumes: Task 2.
- Produces:
  - `EditResult SongEditor.AddBeats(string trackId, int measureIndex, IReadOnlyList<Beat> beats)` appends in order. Atomic: work on `Song.DeepClone()`, swap in on success.
  - `internal static class BeatValidator` with `void ValidateAndResolve(Track track, int measureIndex, Beat beat, int beatOrdinal)` used by both `AddBeats` and `AddTex` (Task 5). It resolves tie frets in place.
- Rules (spec "Validation rules"): string 1..tuning length; fret 0..30 for non-tied notes; at most one note per string per beat; tie lookup walks back through earlier beats of this track (across measures) to the most recent beat that is either a rest or contains a note on the same string; if that beat contains the string, the tie is valid; if it is a rest or no such beat exists, error (beats that only use other strings are skipped, which matches TuxGuitar's `getTiedNoteValue` search, `GP5InputStream.java:443`); tied note fret is copied from that note (if a fret was given and differs: error); bend points strictly ascending position 0..12, value 0..12; `TremoloPicking` in 1..3; tuplet must be supported; overfull measure -> error message `measure M of track-N would be X/Y long, time signature allows A/B` (fractions via `Fraction.ToString()`); underfull after the call -> warning `measure M of track-N is short by X/Y`. Notes are stored sorted by string number. Error messages identify the beat by 1-based ordinal within the call and note by string.

- [ ] **Step 1: Write failing tests:**
  - `AddBeats_FullMeasure_NoWarnings`: four quarter notes in 4/4 -> `Added == 4`, `Warnings` empty.
  - `AddBeats_Underfull_WarnsWithRemainder`: one half note -> one warning containing `1/2`.
  - `AddBeats_Overfull_ThrowsAndChangesNothing`: 4/4 with 3 quarters present, add a half -> throws, measure still has 3 beats.
  - `AddBeats_StringOutsideTuning_Throws`: string 7 on 6-string track; message contains `1..6`.
  - `AddBeats_TieResolvesFretAcrossBarline`: measure 0 ends with `9` on string 1, measure 1 starts with tie on string 1 -> stored fret 9, `Tie == true`.
  - `AddBeats_TieWithoutPrevious_Throws` (first beat of track).
  - `AddBeats_TieAfterRest_Throws`: previous beat is a rest.
  - `AddBeats_TieSkipsBeatsOnOtherStrings`: beats `5` on string 3, then `7` on string 2, then tie on string 3 -> valid, fret 5.
  - `AddBeats_TieWithNoNoteOnString_Throws`: only string 2 has been played, tie on string 3.
  - `AddBeats_ChordSortedByString`: input strings 1,3,2 -> stored 1,2,3.
  - `AddBeats_DuplicateString_Throws`.
  - `AddBeats_BendPositionsNotAscending_Throws`; `AddBeats_BendValue13_Throws`.
  - `AddBeats_UnsupportedTuplet_Throws` (4:3).
  - `AddBeats_SecondCallFailing_KeepsFirstCall`: first call adds 2 beats; second call with a bad note -> throws; measure has 2 beats.
  - From Task 2: `SetTimeSignature_MakingMeasureOverfull_Warns` (4 quarters then set 3/4 -> one warning naming measure 0 and track-1); `SetTuning_DroppingUsedString_Throws` (note on string 6, set 4-string tuning).
- [ ] **Step 2: Run** `dotnet test tests/TuxGuitar.Gp5.Tests --filter FullyQualifiedName~AddBeats|FullyQualifiedName~SongEditorStructure` -> new tests FAIL.
- [ ] **Step 3: Implement** `AddBeats` and `BeatValidator`.
- [ ] **Step 4: Run** the full `TuxGuitar.Gp5.Tests` -> PASS.

---

### Task 4: alphaTex subset parser

**Files:**
- Create: `src/TuxGuitar.Gp5/Tex/TexParser.cs`, `src/TuxGuitar.Gp5/Tex/TexBar.cs`, `src/TuxGuitar.Gp5/Tex/TexParseException.cs`
- Test: `tests/TuxGuitar.Gp5.Tests/Tex/TexParserTests.cs`

**Interfaces:**
- Consumes: Task 1 and Task 2 model types.
- Produces:
  - `sealed record TexBar(TimeSignature? TimeSignature, int? Tempo, bool DoubleBar, IReadOnlyList<Beat> Beats)`
  - `static class TexParser { static IReadOnlyList<TexBar> Parse(string text); }` Pure syntax: no knowledge of tracks or measures. Tied notes come out as `Note { Tie = true, Fret = -1 }` (fret resolved later by `BeatValidator`).
  - `sealed class TexParseException(string message, int line, int column) : Exception`; message format `line L, column C: <problem> near '<token>'`.
- Grammar: exactly the spec section "`add_tex` alphaTex subset". Concrete decisions:
  - Tokens are whitespace separated except inside `{}` and `()`. Bars split on `|`; a trailing `|` does not create an empty bar; a bar with no content at all (`| |`) is an error; a bar containing only comments is an explicit empty measure (`TexBar` with no beats; used by `TexWriter`, Task 8).
  - Default sticky duration `:4` at the start of `Parse`, kept across bars.
  - `b (v1 .. vn)`: n >= 2; point i gets position `round(12 * i / (n - 1))`, value `vi`; values must be integers 0..12.
  - `be (p1 v1 p2 v2 ..)`: p in 0..60, multiple of 5, mapped to p/5.
  - `tu 3` means (3,2); `tu 5`,`6`,`7` -> (n,4); `tu 9`..`13` -> (n,8); `tu (n d)` explicit.
  - `tp N` with N in 1..3 -> `TremoloPicking = N`; `tp` without a number is an error.
  - `x` sets `Dead`; a dead note still needs a fret (`0.3{x}`); alphaTex's `x.3` form is also accepted as fret 0 + dead.
  - `*N` repeats the beat N times (deep copies).
  - `\ts (n d)`, `\tempo N`, `\db` only at bar start; elsewhere an error.
  - Unknown property, unknown metadata, malformed number: error. Never skip input.
- [ ] **Step 1: Write failing tests** (assert parsed structure, not strings):
  - `SingleNote_DefaultQuarter`: `"5.3"` -> 1 bar, 1 beat, quarter, note string 3 fret 5.
  - `StickyDuration_AcrossBars`: `":8 1.1 2.1 | 3.1"` -> 3 beats, all eighths.
  - `BeatDurationOverride_DoesNotChangeSticky`: `":8 1.1.4 2.1"` -> quarter, eighth.
  - `Rest`: `"r.1"` -> one whole rest beat.
  - `Chord_WithNoteProps`: `"(14.2 16.3{b (0 4)}).4{d}"` -> dotted quarter; note string 3 bend [(0,0),(12,4)], string 2 no bend.
  - `Tie_InChord`: `"(-.2 -.3)"` -> both `Tie`.
  - `SingleNote_MixedPropsAfterDuration`: `"11.3.8{d b (0 4 4) v}"` -> beat dotted eighth; note bend [(0,0),(6,4),(12,4)], vibrato.
  - `ChordBraces_RejectNoteProp`: `"(1.1 2.2){h}"` -> `TexParseException`.
  - `Be_MapsOffsets`: `"5.3{be (0 4 10 0 60 0)}"` -> [(0,4),(2,0),(12,0)]; `"5.3{be (7 4)}"` -> throws.
  - `Tuplet_Simple_And_Explicit`: `"{tu 3}"` on a beat -> (3,2); `"{tu (5 4)}"` -> (5,4).
  - `Multiplier`: `":16 7.3{tu 5}*5"` -> 5 beats, independent objects.
  - `Metadata_AtBarStart`: `"\ts (3 4) \tempo 140 \db 1.1"` -> bar with all three set.
  - `Metadata_MidBar_Throws`; `UnknownProperty_Throws` (message contains line and column and the token); `EmptyBar_Throws` (`"1.1 | | 2.1"`).
  - `Comment_Ignored`: `"1.1 // note\n2.1"` -> 2 beats.
  - `CommentOnlyBar_IsEmptyMeasure`: `"1.1.1 |\n// empty\n| 2.1.1"` -> 3 bars, the middle one with no beats.
  - `Effects_AllFlags`: `"5.3{v h pm g sl lr st nh}"` and `"5.3{ah tp 2}"` and `"0.3{x}"` and `"x.3"` -> respective flags set.
- [ ] **Step 2: Run** `dotnet test tests/TuxGuitar.Gp5.Tests --filter FullyQualifiedName~TexParser` -> FAIL.
- [ ] **Step 3: Implement** a hand-written tokenizer plus recursive-descent parser (no parser generator dependency).
- [ ] **Step 4: Run** the same filter -> PASS.

---

### Task 5: `AddTex` on the editor

**Files:**
- Modify: `src/TuxGuitar.Gp5/Editing/SongEditor.cs`
- Test: `tests/TuxGuitar.Gp5.Tests/Editing/AddTexTests.cs`

**Interfaces:**
- Consumes: `TexParser.Parse`, `BeatValidator.ValidateAndResolve`.
- Produces: `EditResult SongEditor.AddTex(string trackId, int startMeasure, string text)`. Converts `TexParseException` to `SongEditException` with the same message. Atomic via `DeepClone`.
- Rules: `startMeasure` in 0..headerCount (equal to count = append); larger -> error. Bar k goes to measure `startMeasure + k`; missing measures are created with the previous header's time signature and tempo (4/4, 120 for the very first) and listed in `CreatedMeasures`. Bar metadata applies to that measure's header before its beats are validated. Beats are appended to existing content (same as `AddBeats`). Fill check per touched measure: overfull -> error, underfull -> warning.

- [ ] **Step 1: Write failing tests:**
  - `AddTex_EmptySong_CreatesMeasures`: new song, one track, `AddTex("track-1", 0, ":1 r | r")` -> 2 headers, `CreatedMeasures == [0, 1]`, no warnings.
  - `AddTex_MetadataSetsHeader`: `"\ts (3 4) \tempo 96 :2 1.1{d}"` -> header 0 is 3/4 at 96.
  - `AddTex_CreatedMeasureInheritsHeader`: after bar with `\ts (3 4) \tempo 96`, next created bar is 3/4 at 96.
  - `AddTex_GapIndex_Throws`: 2 measures, `startMeasure = 3`.
  - `AddTex_ErrorInLaterBar_LeavesSongUnchanged`: 1 track, 0 measures; text with 8 bars where bar 5 is overfull -> throws; `Headers.Count == 0`.
  - `AddTex_TieAcrossCalls`: first call `"9.1.1"`, second call at measure 1 `"-.1.1"` -> fret 9.
  - `AddTex_OtherTracksGetEmptyMeasures`: 2 tracks, add 3 bars to track-2 -> track-1 has 3 empty measures.
  - `AddTex_ParseError_HasPosition`: message contains `line 1, column`.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~AddTex` -> FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** full `TuxGuitar.Gp5.Tests` -> PASS.

---

### Task 6: Golden fixtures and GP5 writer

**Files:**
- Create (scratchpad, not in repo): `make_fixtures.py`
- Create: `tests/fixtures/*.gp5`, `tests/fixtures/README.md`
- Create: `src/TuxGuitar.Gp5/Writing/Gp5BinaryWriter.cs` (primitives), `src/TuxGuitar.Gp5/Writing/Gp5Writer.cs` (song layout)
- Test: `tests/TuxGuitar.Gp5.Tests/Writing/Gp5BinaryWriterTests.cs`, `tests/TuxGuitar.Gp5.Tests/Writing/GoldenTests.cs`
- Modify: `tests/TuxGuitar.Gp5.Tests/TuxGuitar.Gp5.Tests.csproj` (copy `..\fixtures\*.gp5` to output)

**Interfaces:**
- Consumes: model (Task 2), `SongEditor.AddTex` (Task 5) to build test songs.
- Produces:
  - `sealed class Gp5BinaryWriter(Stream stream)` with `WriteI8, WriteU8, WriteBool, WriteI16, WriteI32, WriteF64, Placeholder(int count), WriteByteSizeString(string s, int size), WriteIntSizeString(string s), WriteIntByteSizeString(string s)`; little-endian; UTF-8; `WriteByteSizeString` throws `SongEditException` if the UTF-8 byte length exceeds `size` (never truncates).
  - `static class Gp5Writer { static void Write(Song song, Stream output); }` Precondition: every measure of every track has at least one beat and none is overfull (Task 7 guarantees this; `Write` throws `InvalidOperationException` otherwise).

**Fixture set.** Each fixture is defined by metadata plus alphaTex per track. The C# test builds it with `SongEditor` (`NewSong`, `CreateTrack`, `AddTex`) and every measure in these fixtures is full, so no padding is involved (padding is Task 7). Standard tuning = `[64, 59, 55, 50, 45, 40]`. Tempo 120 unless stated.

| File | Title / Artist | Tracks (name, tuning, tex) |
| --- | --- | --- |
| `minimal.gp5` | "" / "" | Guitar, standard, `:1 r` |
| `notes-chords.gp5` | "Notes" / "Test" | Guitar, standard, `:4 0.6 (0.1 2.3 2.2) :8 r 3.1 :4 5.2 \| :2 5.2 r` |
| `ties.gp5` | "Ties" / "" | Guitar, standard, `:2 5.3 :4 -.3 7.2 \| :4 -.2 (5.3 7.2).2{d} \| (-.3 -.2).1` |
| `bends.gp5` | "Bends" / "" | Guitar, standard, `:4 7.3{b (0 4 4)} -.3{b (4 4)} -.3{be (0 4 10 0 60 0)} (7.2 9.3{b (0 4)})` |
| `effects.gp5` | "Effects" / "" | Guitar, standard, `:8 5.3{v} 7.3{h} 5.3 5.4{pm} 0.4{x} 5.4{g} 7.3{sl} 9.3 \| :8 5.2{lr} 5.2{st} 5.2{tp 2} 12.1{nh} 5.1{ah} r.4{d}` |
| `tuplets.gp5` | "Tuplets" / "" | Guitar, standard, `:8 5.3{tu 3} 5.3{tu 3} 5.3{tu 3} :16 7.3{tu 5}*5 :2 r` |
| `utf8-info.gp5` | "Тест" / "Автор" | "Гитара", standard, `:1 r` |
| `two-tracks.gp5` | "Two" / "" | Guitar, standard, `:1 0.1`; Bass, `[43, 38, 33, 28]`, `:1 0.4` |

MIDI channels per track (both C# and the script): track i (0-based) uses `channel = effectChannel = c_i` where `c` = 0..15 without 9. All other track fields stay at PyGuitarPro `Track` defaults (color red, port 1, fretCount 24, instrument 25, settings tablature+notation+diagramList).

- [ ] **Step 1: Write the fixture script** in the scratchpad. It builds each song with PyGuitarPro (`gp.Song()`; set `title`, `artist`; configure `song.tracks[0]` and append further `gp.Track(song, number=...)` with `strings=[gp.GuitarString(i + 1, p) ...]`, `channel=gp.MidiChannel(channel=c, effectChannel=c)`; add measures with the PyGuitarPro API so every track has one `Measure` per header; beats as `gp.Beat(voice, duration=gp.Duration(value, isDotted, gp.Tuplet(enters, times)), status=gp.BeatStatus.normal or rest)`; notes `gp.Note(beat, value=fret, string=s, type=gp.NoteType.normal|tie|dead)`; bends `gp.BendEffect(type=gp.BendType.bend, value=0, points=[gp.BendPoint(pos, val)])`; tremolo `gp.TremoloPickingEffect(duration=gp.Duration(16))`; slide `[gp.SlideType.legatoSlideTo]`; harmonics `gp.NaturalHarmonic()` / `gp.ArtificialHarmonic()`), hand-translating each tex string in the table. Tied notes get `value` equal to the resolved fret. Writes with `gp.write(song, path, version=(5, 1, 0), encoding='utf-8')`. After writing, it re-reads each file with `gp.parse(path, encoding='utf-8')` and prints track names and beat counts as a sanity check.
- [ ] **Step 2: Run** `py -I <scratchpad>\make_fixtures.py tests\fixtures` (from the repository root) -> 8 files written, sanity output matches the table.
- [ ] **Step 3: Write** `tests/fixtures/README.md`: one section per file with the table row content, the channel rule, the PyGuitarPro version (0.11), the write call, and a note that the generating script is intentionally not committed (Python is not allowed in the repo) and how to regenerate from this description.
- [ ] **Step 4: Write failing tests.** `Gp5BinaryWriterTests`: `WriteIntByteSizeString("ab")` -> `03 00 00 00 02 61 62`; `WriteByteSizeString("ab", 4)` -> `02 61 62 00 00`; `WriteByteSizeString` over size -> throws; `WriteI16(-2)` -> `FE FF`. `GoldenTests`: `[Theory]` over the 8 fixtures; build the song, `Gp5Writer.Write` to a `MemoryStream`, compare to the fixture bytes; on mismatch fail with the first differing offset and 16 bytes of hex from both sides.
- [ ] **Step 5: Run** `--filter FullyQualifiedName~Gp5BinaryWriter|FullyQualifiedName~Golden` -> FAIL.
- [ ] **Step 6: Port the writer.** Follow PyGuitarPro's effective call graph for version 5.1.0 starting at `gp5.py:909` (`writeSong`), including methods inherited from `gp4.py`/`gp3.py` and primitives in `iobase.py`. Write PyGuitarPro defaults for everything the model lacks (page setup, lyrics, RSE, directions, 64 MIDI channels, track settings). Model-to-GP mappings: rest beat = status 2 (rest), notes beat = status normal; tie = note type 2 with fret 0; dead = note type 3; ghost = note flag 0x04; hammer = note effect flags1 0x02; letRing = flags1 0x08; bend = flags1 0x01 with type byte 1, value 0; staccato = flags2 0x01; palmMute = flags2 0x02; tremolo = flags2 0x04 + I8 value; slide = flags2 0x08 + U8 0x02 (legato slide); harmonic = flags2 0x10; vibrato = flags2 0x40; double bar = header flag 0x80. Durations: I8 `log2(value) - 2` (whole -2 .. 64th 4); tuplet writes I32 `Enters`.
- [ ] **Step 7: Run** the same filter until PASS. Record any surprises (field, offset, cause) in a scratch list for `docs/gp5-notes.md` (Task 10).

---

### Task 7: Save preparation and `Save`

**Files:**
- Create: `src/TuxGuitar.Gp5/Writing/SavePreparation.cs`
- Modify: `src/TuxGuitar.Gp5/Editing/SongEditor.cs`
- Create (scratchpad): extend `make_fixtures.py` with `headers.gp5`
- Test: `tests/TuxGuitar.Gp5.Tests/Writing/SavePreparationTests.cs`, add `headers.gp5` to `GoldenTests`

**Interfaces:**
- Consumes: Task 6 writer.
- Produces:
  - `sealed record PaddedMeasure(string TrackId, int MeasureIndex, Fraction Added)`
  - `static class SavePreparation { static (Song Prepared, IReadOnlyList<PaddedMeasure> Padded) Prepare(Song song); }` Works on a deep clone. Order: (1) error if no track or no measure; (2) error listing every overfull (track, measure) as `track-N measure M`; (3) pad each underfull/empty measure by appending rests: repeatedly take the longest of {dotted whole, whole, dotted half, half, ..., dotted 32nd, 32nd, 64th} (dotted checked before plain at each size) whose length <= remaining; if remaining is non-zero and smaller than a 64th, or no candidate fits, throw `SongEditException` naming track and measure; (4) for each header index > 0 whose tempo differs from the previous header, set `TempoChange` on the first beat of that measure in `Tracks[0]`; song tempo = header 0 tempo.
  - `SaveResult SongEditor.Save(string path)` with `sealed record SaveResult(string Path, IReadOnlyList<PaddedMeasure> Padded)`; creates the parent directory, writes to a temp file in the same directory, then moves over the target (no half-written file on error).
  - Writer extension in `Gp5Writer`: beat with `TempoChange` writes beat flag 0x10 and a mix table change as in `gp5.py:1234-1290` with every item absent (-1) except tempo (value, duration 0), `tempoName` empty, `hideTempo` false.
- Fixture `headers.gp5`: title "Headers"; Guitar, standard: `\tempo 100 :1 0.1 | \db :1 0.1 | \ts (3 4) :2 0.1{d} | \tempo 140 :2 0.1{d}`; Bass `[43, 38, 33, 28]`: `:1 0.4` only (measures 1..3 empty, padded by preparation: whole rest, whole rest, dotted half rest, dotted half rest). The script builds the padded rests and the tempo mix table change on the Guitar beat of measure 3 explicitly (`gp.MixTableChange(tempo=gp.MixTableItem(140, 0), hideTempo=False)`), song tempo 100.

- [ ] **Step 1: Write failing tests:**
  - `Prepare_EmptyMeasure_GetsWholeRest` (4/4).
  - `Prepare_ShortBySevenSixteenths_PadsDottedQuarterThenSixteenth`: remaining 7/16 -> dotted quarter (3/8) + 16th.
  - `Prepare_UnpaddableRemainder_Throws`: 4/4 with one eighth triplet (1/12) -> remainder 11/12; triplet leftovers below a 64th cannot be expressed -> throws naming `track-1` and `measure 0`.
  - `Prepare_Overfull_ThrowsListingAll`: two overfull measures (via `SetTimeSignature` shrink) -> message contains both.
  - `Prepare_DoesNotMutateOriginal`.
  - `Prepare_TempoChange_OnFirstTrackFirstBeat`: tempo 100 then 140 -> measure 1 first beat of track-1 has `TempoChange == 140`; measure 0 none.
  - `Save_WritesFileAndReportsPadding` (temp directory).
  - Golden `headers.gp5`.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~SavePreparation|FullyQualifiedName~Golden` -> FAIL.
- [ ] **Step 3: Implement**, regenerate fixtures with the extended script (`py -I ...make_fixtures.py ...`), add `headers.gp5` to `tests/fixtures/README.md`.
- [ ] **Step 4: Run** full `TuxGuitar.Gp5.Tests` -> PASS.

---

### Task 8: alphaTex serializer for `get_song`

**Files:**
- Create: `src/TuxGuitar.Gp5/Tex/TexWriter.cs`
- Test: `tests/TuxGuitar.Gp5.Tests/Tex/TexWriterTests.cs`

**Interfaces:**
- Consumes: model, `TexParser`.
- Produces: `static class TexWriter { static string Write(Song song, Track track); }` One bar per line, bars separated by ` |` at line end. Emits `\ts`/`\tempo` only where the header differs from the previous one (and both on bar 0), `\db` where set. Uses sticky durations (`:N` only on change), `{d}`/`{tu ...}` beat props, tied notes as `-.S`, bends as `be` with offsets position*5, `tp N`, `x` on dead notes. An empty measure is written as a bar containing only `// empty` (the comment-only bar rule from Task 4), so the output always parses back.
- [ ] **Step 1: Write failing tests:**
  - `RoundTrip_AllFixtureSongs`: for each fixture song from Task 6 (built via `AddTex`), `Write` then `AddTex` into a fresh song with same tracks -> structurally equal (compare via a small helper that walks headers/beats/notes).
  - `StickyDuration_Compact`: four eighths -> `:8` appears once.
  - `TiedNote_WrittenAsDash`.
  - `EmptyInteriorMeasure_RoundTrips`.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~TexWriter|FullyQualifiedName~TexParser` -> new tests FAIL.
- [ ] **Step 3: Implement** `TexWriter`.
- [ ] **Step 4: Run** full `TuxGuitar.Gp5.Tests` -> PASS.

---

### Task 9: MCP server and tools

**Files:**
- Create: `src/TuxGuitar.Mcp/Program.cs`, `src/TuxGuitar.Mcp/SessionState.cs`, `src/TuxGuitar.Mcp/Tools/TabTools.cs`, `src/TuxGuitar.Mcp/Dto/BeatDto.cs`, `src/TuxGuitar.Mcp/Dto/DtoMapper.cs`, `src/TuxGuitar.Mcp/ToolDescriptions.cs`
- Test: `tests/TuxGuitar.Mcp.Tests/TabToolsTests.cs`, `tests/TuxGuitar.Mcp.Tests/DtoMapperTests.cs`

**Interfaces:**
- Consumes: `SongEditor` and everything it exposes.
- Produces:
  - `Program.cs`: `Host.CreateApplicationBuilder`, console logging with `LogToStandardErrorThreshold = LogLevel.Trace`, `services.AddSingleton<SessionState>()`, `AddMcpServer().WithStdioServerTransport().WithTools<TabTools>()`.
  - `sealed class SessionState { SongEditor Editor { get; } object Lock { get; } }` (tool calls run under the lock).
  - `[McpServerToolType] sealed class TabTools(SessionState state)` with one method per tool, each `[McpServerTool(Name = "<exact snake_case name>")]` plus `[Description]` on method and parameters. Parameter names match the spec exactly (`track_id`, `measure_index`, `time_signature`, `start_measure`, `bpm`, `tuning`, `beats`, `text`, `path`, `title`, `artist`, `name`, `tempo`). Every method catches `SongEditException` and rethrows `new McpException(ex.Message)`.
  - `sealed record BeatDto(string Duration, bool? Dotted, int[]? Tuplet, NoteDto[] Notes)`; `sealed record NoteDto(int String, int? Fret, bool? Tie, bool? Vibrato, bool? Hammer, bool? PalmMute, bool? TremoloPicking, bool? DeadNote, bool? GhostNote, bool? Slide, bool? LetRing, bool? Staccato, string? Harmonic, int? BendSemitones, JsonElement? Bend)`; JSON names camelCase as in the spec. `static class DtoMapper { static Beat ToBeat(BeatDto dto); }` throws `SongEditException` on bad enum strings or bend shapes. Shorthands: `full` (0,0)(6,4)(12,4); `full-release` (0,0)(4,4)(8,4)(12,0); `hold` (0,4)(12,4); `release` (0,4)(6,0)(12,0); object form `{ "points": [{ "position", "value" }] }`; `bendSemitones` n -> (0,0)(12,2n); both set -> error. `tremoloPicking: true` -> value 2.
  - Responses (exact text): `new_song`/`set_song_info`/`set_tuning`/`set_tempo`/`clear_measure` -> `ok`; `create_track` -> the id; `add_measure` -> the index as text; `set_time_signature` -> `ok` or `ok` + newline + warnings one per line; `add_beats` -> `added: N` + warnings; `add_tex` -> `added: N beats in measures A..B` + `created measures: ...` line if any + warnings; `list_tracks` -> compact JSON `[{"id":..,"name":..,"tuning":[..]}]`; `get_song` -> compact JSON `{title, artist, tracks:[{id,name,tuning,tex}], measures:[{index,ts:[n,d],tempo,doubleBar}]}` with `tex` from `TexWriter`; `save_song` -> `written: <full path>` + `padded: track-1 m3 (+1/2), ...` line if any; `tuxguitar_ping` -> `ok <assembly informational version>`.
  - `ToolDescriptions.cs`: constant strings for `add_beats` (the JSON schema summary from the spec) and `add_tex` (cheat sheet: bars `|`, sticky `:N`, `fret.string`, `(..)` chord, `r`, `-.S` tie, `{d}`, `{tu 3}`, note props list, `b`/`be` with quarter tones and full = 4, `\ts`/`\tempo`/`\db`, one two-bar example with a tied bend). Target: `add_tex` description under 1200 characters.
- [ ] **Step 1: Write failing tests** (instantiate `TabTools` directly with a fresh `SessionState`):
  - `ToolNames_MatchSpec`: reflect over `TabTools` methods with `McpServerToolAttribute`; the set of `Name`s equals the 14 names in the spec.
  - `AddBeats_Json_RoundTrip`: create track, add measure, `add_beats` with a dotted quarter note with `bend: "full"` and a tie -> `get_song` tex contains `b`/`be` and `-.`.
  - `AddBeats_BadString_ThrowsMcpException` with the editor's message.
  - `DtoMapper_BendShorthands` (four shorthands + object form + both-set error).
  - `AddTex_ResponseFormat`: exact response text for a 2-bar input on an empty song.
  - `SaveSong_ResponseListsPadding` (temp directory).
  - `AddTexDescription_Under1200Chars`.
- [ ] **Step 2: Run** `dotnet test tests/TuxGuitar.Mcp.Tests` -> FAIL.
- [ ] **Step 3: Implement.** Verify against the 2.4.0 package that `int[]` and DTO array parameters bind and produce a sensible JSON schema (the SDK delegates to `Microsoft.Extensions.AI`; not verified from source). If `JsonElement?` does not bind for `bend`, use `object?` and handle `JsonElement` inside the mapper.
- [ ] **Step 4: Run** `dotnet test` (whole solution) -> PASS.

---

### Task 10: End-to-end acceptance and documentation

**Files:**
- Create: `tests/TuxGuitar.Mcp.Tests/StdioIntegrationTests.cs`, `tests/TuxGuitar.Mcp.Tests/Acceptance/acceptance.atex`
- Create (scratchpad): `readback.py`
- Create: `README.md`, `docs/alphatex-subset.md`, `docs/gp5-notes.md`

**Interfaces:**
- Consumes: the built server `src/TuxGuitar.Mcp/bin/<Configuration>/net10.0/TuxGuitar.Mcp.dll`.

**Acceptance text** (spec "Acceptance song"; one track "Guitar", standard tuning, `add_tex` at measure 0):

```
\ts (4 4) \tempo 96 :1 r |
\db r |
10.2.4{d} 9.1.8 -.1.4 11.3.8{b (0 4 4)} -.3.8{b (4 4)} |
-.3.1{be (0 4 10 0 60 0) v} |
10.2.4{d} :8 9.1 -.1 11.3{b (0 4 4)} -.3{b (4 4)} -.3{b (4 4)} |
-.3.2{be (0 4 10 0 60 0) v} :8 -.3 11.3 11.3 11.3 |
:16 11.3{h} 9.3 :8 11.4 :4 11.4 -.4{v} :8 9.4 11.4 |
:4 9.3 :8 11.3{b (0 4 4)} -.3{b (4 4)} -.3{be (0 4 10 0 60 0)} :16 9.3 11.4 :4 -.4{v} |
10.2.4{d} :8 9.1 -.1 :4 12.1 :8 14.1{v} |
-.1.1{v} |
10.2.4{d} :8 9.1 -.1 :4 12.1 :8 14.1{b (0 4 4)} |
:8 -.1{b (4 4)} 14.1{v} -.1.2{v} r.4 |
:4 17.1 16.1 14.1 17.2 |
:4 14.1 :8 17.2 14.2 -.2 17.2 -.2 14.2 |
:8 -.2 (14.2 16.3{b (0 4)}).4{d} (-.2 -.3{b (4 4)}) (14.2 16.3{b (0 4)}).4{d} |
:8 (-.2 -.3{b (4 4)}) (14.2 16.3{b (0 4)}) (-.2 -.3{b (4 4)}) 17.2 -.2 14.2 -.2 14.1{b (0 4 4)} |
:8 -.1{be (0 4 10 0 60 0)} 12.1 14.2 12.1 -.1 14.2 -.2 12.2 |
:8 -.2 10.2 -.2 12.1 -.1 10.1 -.1 9.1 |
10.2.1{v} |
-.2.1{v}
```

(`\db` on measure 2 assumes GP draws the double bar at the end of the flagged measure; confirm from PyGuitarPro or GP documentation while writing `docs/gp5-notes.md`, and move the flag to measure index 2 if it is drawn at the start. TuxGuitar ignores the flag either way.)

- [ ] **Step 1: Write the failing integration test** `StdioIntegrationTests.AcceptanceSong_SavesThroughStdio`: start the built server via the SDK client (`McpClient.CreateAsync` with `StdioClientTransport`, command `dotnet`, argument the DLL path; verify exact type names in the 2.4.0 package), assert `ListToolsAsync` returns the 14 names, call `new_song` (title "Acceptance"), `create_track` ("Guitar", standard), `add_tex` with `acceptance.atex`, `save_song` to a temp path; assert the `add_tex` response contains `measures 0..19` and no `short by` warning, and the file exists. Also `Ping_ReturnsOk`.
- [ ] **Step 2: Run** `dotnet build` then `dotnet test tests/TuxGuitar.Mcp.Tests --filter FullyQualifiedName~StdioIntegration` -> PASS once the earlier tasks are done (fix whatever fails).
- [ ] **Step 3: Read-back check.** Make the test also copy the saved file to `%TEMP%\tuxguitar-mcp-acceptance.gp5` (or save there directly). Write `readback.py` in the scratchpad: `gp.parse(path, encoding='utf-8')`; assert 1 track named "Guitar", tuning `[64,59,55,50,45,40]`, 20 measures, all 4/4, tempo 96; per measure the beat duration list equals the expected list derived from the acceptance text (hard-code it in the script); tie flags (`NoteType.tie`) on the expected notes; bend points `(position, value)` for M3 first 11 = `[(0,0),(6,4),(12,4)]` and M4 note = `[(0,4),(2,0),(12,0)]`; vibrato on M4, M10, M19, M20 notes; hammer on M7 first note; M15 chord: string 3 has a bend, string 2 has none. Run `py -I <scratchpad>\readback.py %TEMP%\tuxguitar-mcp-acceptance.gp5` -> prints `ALL CHECKS PASSED`.
- [ ] **Step 4: Documentation.**
  - `README.md`: what it is; requirements (.NET 10 SDK); build (`dotnet build -c Release`); OpenCode registration snippet with `"command": ["dotnet", "<repo>\\src\\TuxGuitar.Mcp\\bin\\Release\\net10.0\\TuxGuitar.Mcp.dll"]`; tool table; `add_tex` quick reference with the two-bar example; "License and provenance" (Gp5 library LGPL-3.0-only as a port of PyGuitarPro 0.11, server and tests MIT, the reference project is MIT and no code was copied from it, fixtures generated with PyGuitarPro as described in `tests/fixtures/README.md`); known limitations (TuxGuitar does not show the double bar flag; the circled note in the acceptance tab has no GP5 equivalent; no `load_song`; state is lost on server restart).
  - `docs/alphatex-subset.md`: complete subset reference with one example per construct, the bend unit explanation, scope rules for `{}`, error behavior, and the `// empty` bar rule.
  - `docs/gp5-notes.md`: the surprises collected in Tasks 6 and 7, units (bend, durations), string encoding decision with the TuxGuitar source reference, the double bar finding.
- [ ] **Step 5: Final verification.** `dotnet build -c Release` with zero warnings; `dotnet test` all green; `readback.py` passes; grep the repo for the em-dash character (U+2014) -> no matches.
- [ ] **Step 6: Manual check (user).** Ask the user to open `%TEMP%\tuxguitar-mcp-acceptance.gp5` in TuxGuitar and compare with the screenshots of the reference tab (`tab-1.png` .. `tab-4.png`, not part of this repository). Expected differences: no double bar line after M2, no circle around the 10 in M19.
