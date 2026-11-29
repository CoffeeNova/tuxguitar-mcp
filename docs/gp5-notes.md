# GP5 notes

Things learned while porting the PyGuitarPro 0.11 GP5 writer (`guitarpro/gp5.py` and the parts of `gp3.py`, `gp4.py` and `models.py` it needs) to C# in `src/TuxGuitar.Gp5/Writing`. The output is checked byte for byte against files written by PyGuitarPro (`tests/fixtures`, see [tests/fixtures/README.md](../tests/fixtures/README.md)), and the acceptance song is read back with PyGuitarPro.

## Units

### Bends

- The model stores bend points as `(position, value)`, position 0..12 and value 0..12 in quarter tones (a full step is 4). TuxGuitar and PyGuitarPro name the unit `SEMITONE_LENGTH` / `semitoneLength = 1`, but it is a quarter tone: TuxGuitar's bend dialog presets use `SEMITONE_LENGTH * 4` for a full bend (`TGBendDialog.java:438-467`).
- The file stores `position * 5` (PyGuitarPro: `round(position * 60 / 12)`) and `value * 25` (`gp3.py:1471-1472`). A full step is 100 on disk. TuxGuitar uses the same scale (`GP5InputStream.java:50-51`, `GP5OutputStream.java:53-54`).
- PyGuitarPro converts back to the model unit when it reads a file, so a read-back shows the same `(position, value)` pairs that were entered.
- alphaTex `b` values are already quarter tones. alphaTex `be` positions are on the 0..60 scale and must be multiples of 5, because TuxGuitar rounds positions to 0..12 when it reads a file and a finer scale would be lost.
- Every bend is written with header type 1 and value 0, the same as TuxGuitar's own writer (`GP5OutputStream.java:652-663`). TuxGuitar's reader skips both (`GP5InputStream.java:642`). Point vibrato is always false.

### Durations

- Durations are exact fractions of a whole note in the model, so tuplets such as 7:4 are validated exactly. Ticks (960 per quarter note) exist only in the writer.
- In the beat header the duration byte is `log2(value) - 2` (whole = -2, quarter = 0, eighth = 1). A tuplet sets beat flag `0x20` and writes the "enters" number as an I32 after the duration byte.
- Only the tuplets GP5 can store are accepted: 3:2, 5:4, 6:4, 7:4, 9:8, 10:8, 11:8, 12:8, 13:8 (`Tuplet.supportedTuplets`, `models.py:400-411`).

## Strings

All GP5 strings are written as UTF-8, not PyGuitarPro's default cp1252, so titles in other scripts survive. TuxGuitar decodes GP strings with a configured charset: it uses the JVM `file.encoding` property, or a charset set in its settings, and falls back to UTF-8 only if that property is null (`GTPSettingsManager.java:35-39`, `GTPSettings.java:5`). Hypothesis, not verified: on a JVM whose default charset is not UTF-8, a non-ASCII title or artist may be shown garbled in TuxGuitar. To confirm, open `tests\fixtures\utf8-info.gp5` in TuxGuitar on such a system. The fixtures are written with `guitarpro.write(song, path, encoding='utf-8')` and read with `guitarpro.parse(path, encoding='utf-8')`. Fixed-size strings (the 40 byte track name) are validated by UTF-8 byte length: too long is an error, never a silent truncation.

## Layout surprises

These are the places where the byte layout differs from what the format descriptions suggest.

- Beat header flag `0x08` (beat effects) is never set, because alphaTex beat vibrato is applied to the notes. All beat effects are default. Note effects use flag `0x08` on the note.
- `Beat.status`: PyGuitarPro's `Beat` defaults to `BeatStatus.empty`, which writes flag `0x40` plus a status byte 0. The writer sets flag `0x40` with status 2 only for rests and writes nothing for normal beats. Fixtures set `BeatStatus.normal` explicitly.
- The beat display flags (I16) come after the notes of the beat, not after the duration.
- Measure headers: every header after the first is preceded by a zero byte. A zero byte (repeat alternative placeholder) and the triplet feel byte follow the header data. The first header always carries flags `0x01`, `0x02` and `0x40` (key signature `00 00` after the denominator). Later headers only carry what changed. The beams bytes `02 02 02 02` appear whenever `0x01` or `0x02` is set. In `gp5.py:1077`, `(flags & 0x10) == 0` relies on `&` binding tighter than `==` in Python, which is not the case in C-like languages.
- Tracks: one extra zero byte before the first track and one after the last (version 5.1). The track name is one length byte plus 40 padded bytes. The clef transposition is 12 when the lowest string is below MIDI 35 (the bass fixture) and 0 otherwise, written twice.
- Page setup: the header and footer elements are `0xFF` (PyGuitarPro takes `all & 0xff`), and the second flags byte is `0x01`.
- Measure data is written measure-major: all tracks of measure 0, then all tracks of measure 1. Every track has two voices per measure and the second voice is always the empty `00 00 00 00`. A line break byte follows.
- Chord notes are written sorted by string, whatever the input order.
- A note with both the tie and the dead flag is written as a tie (there is one type byte).

## Ties

A tied note is written with note type `tie` and fret 0, as PyGuitarPro does. TuxGuitar resolves the fret from the previous note on that string (`GP5InputStream.java:443`). The model keeps the copied fret for validation and display, and the fret is checked against the note it continues. Effects on tied notes (bend, vibrato) are written normally, which is what makes bends across tied notes work.

## Tempo

GP5 measure headers have no tempo field. The song tempo is one value in the song header, taken from measure 0. A tempo change on a later measure is written as a `MixTableChange` on the first beat of that measure in the first track: tempo set, empty tempo name, duration 0, `hideTempo` false (PyGuitarPro defaults it to true, so it must be set explicitly), every other value -1. The model keeps the tempo on the measure header, and a pre-write step converts it.

## Padding at save time

Before writing, underfull and empty measures are padded with explicit rests, and then the tempo changes are attached, so every (track, measure) has a beat that can carry a mix table change. Neither step changes the in-memory song. An empty measure gets one whole-measure rest. If the missing length cannot be written as rests of 64th notes or longer, saving fails with `Cannot pad track-1 measure 0: ...`.

`save_song` writes to a temporary file `.<target name>.<guid>.tmp` in the target directory and then moves it into place, so a failure never leaves a half-written target.

## Double bar

`\db` sets the header flag `0x80` on the measure it is written on (`gp4.py:101-102` for writing, `gp3.py:236` and `gp5.py:326` for reading, `MeasureHeader.hasDoubleBar` in `models.py:521`).

What is verified:

- The flag exists and means "presence of a double bar". PyGuitarPro documents it only as `0x80: presence of a double bar` (`gp3.py:183`), and the GP4 format description says the same: [GP4format.html](https://dguitar.sourceforge.net/GP4format.html).
- TuxGuitar's GP5 reader does not read the flag (`GP5InputStream.java:349-390` checks only `0x01` to `0x40`). The line never appears in TuxGuitar, whatever position is chosen.
- The Guitar Pro 8 manual says the double bar line "indicates a change of section, key signature, or other major change" and that Guitar Pro inserts it at key signature changes ([Bar Symbols in Guitar Pro 8](https://www.guitar-pro.com/docs/gp8/score/note/symbols/bars)). It does not say on which side of the flagged measure the line is drawn.

What is not verified: whether Guitar Pro draws the line at the start or at the end of the flagged measure. No primary source found states it. Hypothesis: the line is drawn at the end of the flagged measure, since a double bar normally closes a section. To confirm, open a file that has `hasDoubleBar` on exactly one measure in Guitar Pro (or in a reader such as alphaTab) and see on which side of that measure the line appears. The acceptance song sets the flag on measure index 1 (the second measure), which puts the line between measures 2 and 3 if the hypothesis holds. If it turns out the line is drawn at the start of the flagged measure, move `\db` in `tests/TuxGuitar.Mcp.Tests/Acceptance/acceptance.atex` to measure index 2 and update the read-back expectation.
