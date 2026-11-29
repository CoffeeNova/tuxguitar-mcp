using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Editing;

/// <summary>
/// Validates a beat that is about to be appended to <paramref name="track"/> at
/// <c>measureIndex</c> and resolves tie frets in place. Ties look back through the beats already stored in the track.
/// </summary>
internal static class BeatValidator
{
    private const int MaxFret = 30;

    internal static void ValidateAndResolve(Track track, int measureIndex, Beat beat, int beatOrdinal)
    {
        var prefix = $"Beat {beatOrdinal}";

        if (beat.Duration.Tuplet is { } t && !Tuplet.IsSupported(t.Enters, t.Times))
        {
            throw new SongEditException(
                $"{prefix}: tuplet {t.Enters}:{t.Times} is not supported (allowed: 3:2, 5:4, 6:4, 7:4, 9:8, 10:8, 11:8, 12:8, 13:8).");
        }

        var seen = new HashSet<int>();
        foreach (var note in beat.Notes)
        {
            var where = $"{prefix}, string {note.String}";

            if (note.String < 1 || note.String > track.Tuning.Count)
            {
                throw new SongEditException(
                    $"{prefix}: string {note.String} is out of range (allowed: 1..{track.Tuning.Count}).");
            }

            if (!seen.Add(note.String))
            {
                throw new SongEditException($"{where}: string {note.String} is used by more than one note in the beat.");
            }

            if (note.Tie)
            {
                ResolveTie(track, measureIndex, note, where);
            }
            else if (note.Fret is < 0 or > MaxFret)
            {
                throw new SongEditException($"{where}: fret {note.Fret} is out of range (allowed: 0..{MaxFret}).");
            }

            if (note.TremoloPicking is { } tp && tp is < 1 or > 3)
            {
                throw new SongEditException($"{where}: tremolo picking {tp} is out of range (allowed: 1..3).");
            }

            ValidateBend(note, where);
        }

        beat.Notes = beat.Notes.OrderBy(n => n.String).ToList();
    }

    private static void ResolveTie(Track track, int measureIndex, Note note, string where)
    {
        var previous = FindPrevious(track, measureIndex, track.Measures[measureIndex].Beats.Count, note.String, out var wasRest);
        if (previous is null)
        {
            throw new SongEditException(wasRest
                ? $"{where}: tie has nothing to continue, the previous beat is a rest."
                : $"{where}: tie has nothing to continue, no earlier note on string {note.String}.");
        }

        if (note.Fret != -1 && note.Fret != previous.Fret)
        {
            throw new SongEditException(
                $"{where}: tied note has fret {note.Fret} but the note it continues has fret {previous.Fret}.");
        }

        note.Fret = previous.Fret;
    }

    /// <summary>
    /// Finds the note a tie on <paramref name="str"/> continues. Looks at the beats before index
    /// <paramref name="beatLimit"/> of measure <paramref name="measureIndex"/>, then back through earlier measures.
    /// A rest stops the search (<paramref name="wasRest"/> is set).
    /// </summary>
    internal static Note? FindPrevious(Track track, int measureIndex, int beatLimit, int str, out bool wasRest)
    {
        wasRest = false;
        for (var m = measureIndex; m >= 0; m--)
        {
            var beats = track.Measures[m].Beats;
            var start = m == measureIndex ? beatLimit : beats.Count;
            for (var b = start - 1; b >= 0; b--)
            {
                if (beats[b].IsRest)
                {
                    wasRest = true;
                    return null;
                }

                var match = beats[b].Notes.FirstOrDefault(n => n.String == str);
                if (match is not null)
                {
                    return match;
                }
            }
        }

        return null;
    }

    private static void ValidateBend(Note note, string where)
    {
        if (note.Bend is not { } bend)
        {
            return;
        }

        var last = -1;
        foreach (var point in bend)
        {
            if (point.Position is < 0 or > 12)
            {
                throw new SongEditException($"{where}: bend position {point.Position} is out of range (allowed: 0..12).");
            }

            if (point.Value is < 0 or > 12)
            {
                throw new SongEditException($"{where}: bend value {point.Value} is out of range (allowed: 0..12).");
            }

            if (point.Position <= last)
            {
                throw new SongEditException(
                    $"{where}: bend positions must be strictly ascending, got {point.Position} after {last}.");
            }

            last = point.Position;
        }
    }
}
