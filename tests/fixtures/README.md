# Golden fixtures

These `.gp5` files are the byte-for-byte reference for `Gp5Writer`. They were written by PyGuitarPro 0.11 (`guitarpro.write(song, path, version=(5, 1, 0), encoding='utf-8')`) and are committed as binary files. `GoldenTests` builds the same song with `SongEditor` (the fixture definitions live in `tests/TuxGuitar.Gp5.Tests/Fixtures/FixtureSongs.cs`), writes it with `Gp5Writer` and compares the bytes. On a mismatch the test reports the first differing offset and 16 bytes from both sides. If a comparison fails, fix the writer, not the fixture.

The generating script is intentionally not committed, because Python is not allowed in this repository. To regenerate, build each song with PyGuitarPro 0.11 as described below and write it with the call above.

## Common rules

- Standard tuning is `[64, 59, 55, 50, 45, 40]` (string 1 first). Tempo 120, every measure is 4/4 and full.
- Song: `gp.Song(tracks=[], measureHeaders=[])` with only `title`, `artist` and `tempo` set, so every other field keeps its PyGuitarPro default. Tracks are `gp.Track` objects with the default color, port, fret count, instrument and settings.
- MIDI channels: track i (0-based) uses `channel = effectChannel = c_i`, where `c` is 0..63 without the percussion channels (`c % 16 == 9`), so the first tracks use 0, 1, 2, ... 8, 10, 11, ...
- Beats are written to voice 0 only. Each beat uses `status=normal` when it has notes and `status=rest` otherwise. Tied notes carry the resolved fret as `value` and `type=tie`. Dead notes use `type=dead`.
- Bend points are `(position, value)` with position 0..12 and value in quarter tones. The file stores `position * 5` and `value * 25`.

## Files

### `minimal.gp5`

Title `""`, artist `""`. Track "Guitar", standard tuning, tex `:1 r`.

### `notes-chords.gp5`

Title "Notes", artist "Test". Track "Guitar", standard tuning, tex `:4 0.6 (0.1 2.3 2.2) :8 r 3.1 :4 5.2 | :2 5.2 r`. Covers single notes, a chord whose notes are not in string order, rests and a second measure.

### `ties.gp5`

Title "Ties", artist `""`. Track "Guitar", standard tuning, tex `:2 5.3 :4 -.3 7.2 | :4 -.2 (5.3 7.2).2{d} | (-.3 -.2).1`. Covers ties inside a measure, across barlines and inside a chord, and a dotted chord.

### `bends.gp5`

Title "Bends", artist `""`. Track "Guitar", standard tuning, tex `:4 7.3{b (0 4 4)} -.3{b (4 4)} -.3{be (0 4 10 0 60 0)} (7.2 9.3{b (0 4)})`. The bend points are `(0,0) (6,4) (12,4)`, `(0,4) (12,4)`, `(0,4) (2,0) (12,0)` and `(0,0) (12,4)`. Every bend is `BendEffect(type=bend, value=0)`.

### `effects.gp5`

Title "Effects", artist `""`. Track "Guitar", standard tuning, tex `:8 5.3{v} 7.3{h} 5.3 5.4{pm} 0.4{x} 5.4{g} 7.3{sl} 9.3 | :8 5.2{lr} 5.2{st} 5.2{tp 2} 12.1{nh} 5.1{ah} r.4{d}`. Vibrato, hammer, palm mute, dead note, ghost note, legato slide (`[SlideType.legatoSlideTo]`), let ring, staccato, tremolo picking (`TremoloPickingEffect(Duration(16))`), natural harmonic (`NaturalHarmonic()`), artificial harmonic (`ArtificialHarmonic()`, PyGuitarPro fills the pitch from the sounding note) and a dotted quarter rest.

### `tuplets.gp5`

Title "Tuplets", artist `""`. Track "Guitar", standard tuning, tex `:8 5.3{tu 3} 5.3{tu 3} 5.3{tu 3} :16 7.3{tu 5}*5 :2 r`. Tuplets are `Tuplet(3, 2)` and `Tuplet(5, 4)`.

### `utf8-info.gp5`

Title "Тест", artist "Автор". Track "Гитара", standard tuning, tex `:1 r`. Checks that strings are UTF-8 (the file is written with `encoding='utf-8'`).

### `two-tracks.gp5`

Title "Two", artist `""`. Track "Guitar", standard tuning, tex `:1 0.1`. Track "Bass", tuning `[43, 38, 33, 28]`, tex `:1 0.4`. Covers two channels, the bass clef transposition and measure-major ordering of the measure data.

### `headers.gp5`

Title "Headers", artist `""`, song tempo 100, four measures. Track "Guitar", standard tuning, tex `\tempo 100 :1 0.1 | \db :1 0.1 | \ts (3 4) :2 0.1{d} | \tempo 140 :2 0.1{d}`. Track "Bass", tuning `[43, 38, 33, 28]`, tex `:1 0.4` (measures 1..3 are empty). Headers: measure 1 has `hasDoubleBar = True`, measures 2 and 3 are 3/4. The golden test builds this song with `SongEditor`, runs `SavePreparation.Prepare` and writes the result, because the file contains what preparation adds: Bass rests (measure 1 whole, measures 2 and 3 dotted half) and a tempo `MixTableChange(tempo=MixTableItem(140, 0), hideTempo=False)` on the Guitar beat of measure 3. Covers time signature changes, the double bar flag, padding and the tempo mix table change.
