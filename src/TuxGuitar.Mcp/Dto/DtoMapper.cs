using System.Text.Json;
using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Mcp.Dto;

public static class DtoMapper
{
    private const string BendShorthands = "full, full-release, hold, release";

    public static List<Beat> ToBeats(IReadOnlyList<BeatDto?>? dtos)
    {
        var beats = new List<Beat>();
        for (var i = 0; i < (dtos?.Count ?? 0); i++)
        {
            var dto = dtos![i] ?? throw new SongEditException($"beats[{i}] is null.");
            beats.Add(ToBeat(dto, i));
        }

        return beats;
    }

    public static Beat ToBeat(BeatDto dto) => ToBeat(dto, null);

    private static Beat ToBeat(BeatDto dto, int? beatIndex)
    {
        var tuplet = ToTuplet(dto.Tuplet);
        var notes = new List<Note>();
        var dtoNotes = dto.Notes ?? [];
        for (var i = 0; i < dtoNotes.Length; i++)
        {
            var note = dtoNotes[i]
                ?? throw new SongEditException($"{(beatIndex is { } b ? $"beats[{b}]." : "")}notes[{i}] is null.");
            notes.Add(ToNote(note));
        }

        return new Beat
        {
            Duration = new BeatDuration(ToDuration(dto.Duration), dto.Dotted ?? false, tuplet),
            Notes = notes,
        };
    }

    private static DurationValue ToDuration(string? text) => text switch
    {
        "whole" => DurationValue.Whole,
        "half" => DurationValue.Half,
        "quarter" => DurationValue.Quarter,
        "eighth" => DurationValue.Eighth,
        "16th" => DurationValue.Sixteenth,
        "32nd" => DurationValue.ThirtySecond,
        "64th" => DurationValue.SixtyFourth,
        _ => throw new SongEditException(
            $"Unknown duration '{text}' (allowed: whole, half, quarter, eighth, 16th, 32nd, 64th)."),
    };

    private static Tuplet? ToTuplet(int[]? tuplet)
    {
        if (tuplet is null)
        {
            return null;
        }

        if (tuplet.Length != 2)
        {
            throw new SongEditException($"Tuplet must be [enters, times] (for example [3, 2]), got {tuplet.Length} values.");
        }

        return new Tuplet(tuplet[0], tuplet[1]);
    }

    private static Note ToNote(NoteDto dto)
    {
        var tie = dto.Tie ?? false;
        if (dto.Fret is null && !tie)
        {
            throw new SongEditException($"Note on string {dto.String} has no fret (fret may only be omitted on a tied note).");
        }

        if (dto.Bend is { ValueKind: not JsonValueKind.Null } && dto.BendSemitones is not null)
        {
            throw new SongEditException(
                $"Note on string {dto.String}: give either bend or bendSemitones, not both.");
        }

        return new Note
        {
            String = dto.String,
            Fret = dto.Fret ?? -1,
            Tie = tie,
            Vibrato = dto.Vibrato ?? false,
            Hammer = dto.Hammer ?? false,
            PalmMute = dto.PalmMute ?? false,
            TremoloPicking = dto.TremoloPicking == true ? 2 : null,
            Dead = dto.DeadNote ?? false,
            Ghost = dto.GhostNote ?? false,
            Slide = dto.Slide ?? false,
            LetRing = dto.LetRing ?? false,
            Staccato = dto.Staccato ?? false,
            Harmonic = ToHarmonic(dto.Harmonic),
            Bend = ToBend(dto),
        };
    }

    private static HarmonicKind ToHarmonic(string? text) => text switch
    {
        null => HarmonicKind.None,
        "natural" => HarmonicKind.Natural,
        "artificial" => HarmonicKind.Artificial,
        _ => throw new SongEditException($"Unknown harmonic '{text}' (allowed: natural, artificial)."),
    };

    private static BendPoint[]? ToBend(NoteDto dto)
    {
        if (dto.BendSemitones is { } semitones)
        {
            if (semitones is < 0 or > 6)
            {
                throw new SongEditException(
                    $"Note on string {dto.String}: bendSemitones {semitones} is out of range (allowed: 0..6).");
            }

            return [new BendPoint(0, 0), new BendPoint(12, semitones * 2)];
        }

        if (dto.Bend is not { } bend || bend.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return bend.ValueKind switch
        {
            JsonValueKind.String => ShorthandBend(bend.GetString()),
            JsonValueKind.Object => PointsBend(bend),
            _ => throw new SongEditException($"bend must be a shorthand string ({BendShorthands}) or an object with points."),
        };
    }

    private static BendPoint[] ShorthandBend(string? name) => name switch
    {
        "full" => [new(0, 0), new(6, 4), new(12, 4)],
        "full-release" => [new(0, 0), new(4, 4), new(8, 4), new(12, 0)],
        "hold" => [new(0, 4), new(12, 4)],
        "release" => [new(0, 4), new(6, 0), new(12, 0)],
        _ => throw new SongEditException($"Unknown bend '{name}' (allowed: {BendShorthands}, or an object with points)."),
    };

    private static BendPoint[] PointsBend(JsonElement bend)
    {
        if (!TryGetIgnoreCase(bend, "points", out var points) || points.ValueKind != JsonValueKind.Array)
        {
            throw new SongEditException("bend object needs a points array: { \"points\": [{ \"position\": 0, \"value\": 0 }, ...] }.");
        }

        var result = new List<BendPoint>();
        foreach (var point in points.EnumerateArray())
        {
            if (point.ValueKind != JsonValueKind.Object
                || !TryGetInt(point, "position", out var position)
                || !TryGetInt(point, "value", out var value))
            {
                throw new SongEditException("Every bend point needs integer position and value: { \"position\": 0, \"value\": 0 }.");
            }

            result.Add(new BendPoint(position, value));
        }

        return result.ToArray();
    }

    private static bool TryGetInt(JsonElement element, string name, out int value)
    {
        value = 0;
        return TryGetIgnoreCase(element, name, out var found) && found.ValueKind == JsonValueKind.Number && found.TryGetInt32(out value);
    }

    private static bool TryGetIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
