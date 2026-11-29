using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Writing;

/// <summary>Rest padding added to one measure by save preparation. <paramref name="Added"/> is in whole notes.</summary>
public sealed record PaddedMeasure(string TrackId, int MeasureIndex, Fraction Added);

/// <summary>
/// Pre-write step: pads underfull and empty measures with explicit rests, then attaches tempo changes as beat
/// tempo changes (written as mix table changes). Works on a deep clone, the input song is never modified.
/// </summary>
public static class SavePreparation
{
    // Longest first. At each size the dotted value is checked before the plain one.
    private static readonly BeatDuration[] Candidates = BuildCandidates();

    public static (Song Prepared, IReadOnlyList<PaddedMeasure> Padded) Prepare(Song song)
    {
        if (song.Tracks.Count == 0 || song.Headers.Count == 0)
        {
            throw new SongEditException("The song needs at least one track and one measure before it can be saved.");
        }

        var overfull = new List<string>();
        foreach (var track in song.Tracks)
        {
            for (var m = 0; m < track.Measures.Count; m++)
            {
                var length = song.Headers[m].TimeSignature.Length;
                if (track.Measures[m].Filled > length)
                {
                    overfull.Add($"{track.Id} measure {m}");
                }
            }
        }

        if (overfull.Count > 0)
        {
            throw new SongEditException($"Cannot save, overfull measures: {string.Join(", ", overfull)}.");
        }

        var prepared = song.DeepClone();
        var padded = new List<PaddedMeasure>();
        foreach (var track in prepared.Tracks)
        {
            for (var m = 0; m < track.Measures.Count; m++)
            {
                var measure = track.Measures[m];
                var remaining = prepared.Headers[m].TimeSignature.Length - measure.Filled;
                if (remaining == Fraction.Zero)
                {
                    continue;
                }

                var added = remaining;
                while (remaining > Fraction.Zero)
                {
                    var duration = Candidates.FirstOrDefault(c => c.Length <= remaining);
                    if (duration is null)
                    {
                        throw new SongEditException(
                            $"Cannot pad {track.Id} measure {m}: the remaining {remaining} of a whole note is shorter than a 64th note.");
                    }

                    measure.Beats.Add(new Beat { Duration = duration });
                    remaining -= duration.Length;
                }

                padded.Add(new PaddedMeasure(track.Id, m, added));
            }
        }

        // Ties are checked after padding so that padded rests act as barriers.
        var brokenTies = FindBrokenTies(prepared);
        if (brokenTies.Count > 0)
        {
            throw new SongEditException($"Cannot save, broken ties: {string.Join("; ", brokenTies)}.");
        }

        for (var m = 1; m < prepared.Headers.Count; m++)
        {
            var tempo = prepared.Headers[m].Tempo;
            if (tempo != prepared.Headers[m - 1].Tempo)
            {
                prepared.Tracks[0].Measures[m].Beats[0].TempoChange = tempo;
            }
        }

        return (prepared, padded);
    }

    private static List<string> FindBrokenTies(Song song)
    {
        var broken = new List<string>();
        foreach (var track in song.Tracks)
        {
            for (var m = 0; m < track.Measures.Count; m++)
            {
                var beats = track.Measures[m].Beats;
                for (var b = 0; b < beats.Count; b++)
                {
                    foreach (var note in beats[b].Notes.Where(n => n.Tie))
                    {
                        var previous = BeatValidator.FindPrevious(track, m, b, note.String, out _);
                        if (previous is null)
                        {
                            broken.Add($"{track.Id} measure {m}: tie on string {note.String} has no note to continue");
                        }
                        else if (previous.Fret != note.Fret)
                        {
                            broken.Add(
                                $"{track.Id} measure {m}: tied fret {note.Fret} differs from the previous note's fret {previous.Fret} on string {note.String}");
                        }
                    }
                }
            }
        }

        return broken;
    }

    private static BeatDuration[] BuildCandidates()
    {
        var list = new List<BeatDuration>();
        foreach (var value in new[]
        {
            DurationValue.Whole, DurationValue.Half, DurationValue.Quarter, DurationValue.Eighth,
            DurationValue.Sixteenth, DurationValue.ThirtySecond,
        })
        {
            list.Add(new BeatDuration(value, true));
            list.Add(new BeatDuration(value));
        }

        list.Add(new BeatDuration(DurationValue.SixtyFourth));
        return list.ToArray();
    }
}
