# alphaTex subset reference

`add_tex` accepts a subset of [alphaTex](https://alphatab.net/docs/alphatex/introduction). Anything outside the subset is an error that names the line, the column and the offending token (`line 2, column 5: unknown property near 'zz'`). Unknown input is never ignored. The parser is `src/TuxGuitar.Gp5/Tex/TexReader.cs`.

## Bars

Bars are separated by `|`. The first bar goes into `start_measure`, which may be at most the current measure count (appending right after the last measure is allowed, a gap is an error). Bars past the end of the song are created automatically with the time signature and tempo of the previous measure, and the response lists them in a `created measures:` line.

```
:4 5.3 5.3 5.3 5.3 | 7.3*4
```

- Newlines and spaces are plain whitespace. A bar may span several lines.
- A `|` with nothing before it is an error (`empty bar`). A trailing `|` at the very end of the text adds nothing.
- A bar that contains only a `//` comment is an explicit empty measure. This is the way to skip a measure on purpose. A comment placed after the final `|` therefore also adds an empty measure.

```
:4 5.3 5.3 5.3 5.3 |
// empty |
:4 7.3 7.3 7.3 7.3
```

## Comments

`//` starts a comment that runs to the end of the line.

## Bar metadata

Metadata goes at the start of a bar, before the first beat. After a beat it is an error.

| Tag | Meaning | Example |
| --- | --- | --- |
| `\ts (n d)` | Time signature. The denominator must be 1, 2, 4, 8, 16 or 32. | `\ts (3 4)` |
| `\tempo bpm` | Tempo in bpm for this measure (at least 1). | `\tempo 96` |
| `\db` | Double bar flag on this measure's header. An extension with no alphaTex equivalent. TuxGuitar does not display it. | `\db r` |

Each tag may appear once per bar. A second `\ts`, `\tempo` or `\db` in the same bar is an error, and so is any other tag.

```
\ts (4 4) \tempo 96 :1 r | \db \ts (3 4) :2 r.4 | \tempo 120 :4 5.3*4
```

A tempo change on a later measure is written into the GP5 file as a mix table change, because GP5 measure headers have no tempo field (see [gp5-notes.md](gp5-notes.md)).

## Durations

- Sticky duration: `:1 :2 :4 :8 :16 :32 :64` applies to every following beat until it changes, also across bars. The default at the start of each call is `:4`.
- Suffix: `.N` after a note, chord or rest sets the duration of that beat only. It does not change the sticky duration.
- `*N` repeats the beat N times (`N` must be 1..2048, so `*0` and `*2049` are errors). The repeats are exact copies.

```
:8 5.3 5.3 7.3.4 5.3*2
```

Here the `7.3.4` beat is a quarter, the others are eighths.

## Beat content

| Form | Meaning | Example |
| --- | --- | --- |
| `fret.string` | Single note. Strings are 1-based, string 1 is the highest. Frets are 0 to 30. | `10.2` |
| `(fret.string ...)` | Chord. Notes are stored sorted by string, whatever the input order. | `(0.1 2.3 2.2)` |
| `r` | Rest. | `r.4` |
| `-.string` | Tie. Continues the most recent earlier note on that string. The fret is copied, so it is omitted. Also valid inside a chord. | `-.3`, `(-.2 -.3)` |
| `x.string` | Dead note (same as `{x}` on the note). | `x.3` |

A tie looks back across barlines to the most recent beat that is a rest or has a note on the same string. Beats that use only other strings are skipped. If that beat is a rest, or there is none, the call fails. Effects on a tied note (bend, vibrato) are kept.

## Properties

Properties are written in `{}` and are separated by spaces. The `{` must directly follow the note, chord or duration with no space: `5.3{v}` is valid, `5.3 {v}` is rejected as unexpected input. The positions where `{}` is accepted:

- right after a single note: `11.3{b (0 4 4)}`
- right after the duration suffix: `11.3.8{b (0 4 4)}`
- right after a note inside a chord: `(14.2 16.3{b (0 4)})`
- right after the closing `)` of a chord or after its duration suffix: `(5.3 5.4){d}`, `(5.3 5.4).4{d}`
- right after `r` or its duration suffix: `r.4{d}`

Every property name has one fixed scope, so a single-note beat may mix beat and note properties in one block: `11.3.8{d b (0 4) v}`.

### Beat properties

| Property | Meaning |
| --- | --- |
| `d` | Dotted. |
| `tu 3` | Tuplet. `tu N` means 3:2 for 3, N:4 for 5 to 7, N:8 for 9 to 13. |
| `tu (n d)` | Tuplet with explicit ratio. Only 3:2, 5:4, 6:4, 7:4, 9:8, 10:8, 11:8, 12:8, 13:8 exist in GP5. |

Beat properties cannot be set on a single note inside a chord. Write them after the chord. Each beat takes one tuplet.

```
:8 5.3{tu 3} 5.3{tu 3} 5.3{tu 3} :16 7.3{tu 5}*5 :2 r
```

### Note properties

| Property | Meaning |
| --- | --- |
| `v` | Vibrato. |
| `h` | Hammer-on or pull-off (legato) from this note to the next. |
| `pm` | Palm mute. |
| `x` | Dead note. |
| `g` | Ghost note. |
| `sl` | Slide (legato slide). |
| `lr` | Let ring. |
| `st` | Staccato. |
| `tp N` | Tremolo picking, N is 1, 2 or 3 (eighth, sixteenth, thirty-second). |
| `nh` | Natural harmonic. |
| `ah` | Artificial harmonic. |
| `b (v1 v2 ...)` | Bend, see below. |
| `be (pos val ...)` | Bend with exact positions, see below. |

A note takes at most one harmonic and one bend. On a rest, note properties are an error. On a whole chord (after the `)`), only `v` is accepted and it applies to every note of the chord. Other note properties must be written on the note inside the parentheses.

```
(14.2 16.3{b (0 4)}).4{d} (-.2 -.3{b (4 4)}) (5.3 7.2){v}
```

## Bends

Bend values are in quarter tones, the unit TuxGuitar and PyGuitarPro use internally: a half step is 2, a full step is 4, 0 is the unbent pitch. Values are 0 to 12. Positions run from 0 (start of the note) to 12 (end of the note) in the model and must strictly ascend.

### `b (v1 v2 ...)`

At least two values. They are spread evenly over positions 0..12 and rounded to whole positions (halves round away from zero).

| Text | Points (position, value) | Meaning |
| --- | --- | --- |
| `b (0 4)` | (0,0) (12,4) | Bend up a full step over the note. |
| `b (4 4)` | (0,4) (12,4) | Already bent a full step, hold. Use on a tied note that continues a bend. |
| `b (0 4 4)` | (0,0) (6,4) (12,4) | Bend up in the first half, hold. |
| `b (0 4 0)` | (0,0) (6,4) (12,0) | Bend up and release. |

### `be (pos1 val1 pos2 val2 ...)`

Exact points. Positions use the alphaTex 0..60 scale, must be multiples of 5 and are divided by 5 to get the model position 0..12. Any other position is an error. Values are quarter tones as above.

| Text | Points (position, value) | Meaning |
| --- | --- | --- |
| `be (0 4 10 0 60 0)` | (0,4) (2,0) (12,0) | Starts bent a full step, releases quickly, stays unbent. Use on a tied note that releases a bend. |

A bend may sit on a tied note, so a bend can span several notes: bend up on the attack, hold on the tied note (`b (4 4)`), release on the next tied note (`be (0 4 10 0 60 0)`).

## Errors

Every error is a one-line message with the position of the problem, and nothing is changed in the song (the call is atomic). Typical messages:

- `unknown bar metadata`, `duplicate \tempo in bar`, `bar metadata is only allowed at the start of a bar`
- `unexpected input` (for example a space before `{`, a stray character, or a beat property in the wrong place)
- `unknown property`, `missing '}'`, `missing ')'`
- `unsupported duration (use 1, 2, 4, 8, 16, 32 or 64)`, `unsupported tuplet ...`
- `be position must be 0..60 and a multiple of 5`, `bend value must be 0..12`
- `multiplier must be 1..2048`, `\ts needs (numerator denominator) with denominator 1, 2, 4, 8, 16 or 32`
- `empty bar`

After parsing, the editor checks the content against the song: unknown track, string outside the tuning, fret outside 0..30, tie without a predecessor, a tied fret that does not match, bend points not ascending, and a measure that would become longer than its time signature. A measure that stays shorter than its time signature is accepted with a warning (`measure M of track-N is short by ...`).

## Example

Measures 5 and 15 of the acceptance song: a dotted quarter, ties, a bend that is held and released across tied notes, and a chord with a unison bend on one string only.

```
10.2.4{d} :8 9.1 -.1 11.3{b (0 4 4)} -.3{b (4 4)} -.3{b (4 4)} |
:8 -.2 (14.2 16.3{b (0 4)}).4{d} (-.2 -.3{b (4 4)}) (14.2 16.3{b (0 4)}).4{d}
```
