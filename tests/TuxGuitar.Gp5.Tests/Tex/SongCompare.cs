using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tests.Tex;

/// <summary>Structural song comparison. <see cref="Difference"/> returns an empty string when equal, else a description of the first difference.</summary>
internal static class SongCompare
{
    public static string Difference(Song a, Song b)
    {
        if (a.Title != b.Title || a.Artist != b.Artist)
        {
            return "title/artist";
        }

        if (a.Headers.Count != b.Headers.Count)
        {
            return $"header count {a.Headers.Count} vs {b.Headers.Count}";
        }

        for (var i = 0; i < a.Headers.Count; i++)
        {
            var (x, y) = (a.Headers[i], b.Headers[i]);
            if (x.TimeSignature != y.TimeSignature || x.Tempo != y.Tempo || x.DoubleBar != y.DoubleBar)
            {
                return $"header {i}: {x.TimeSignature}/{x.Tempo}/{x.DoubleBar} vs {y.TimeSignature}/{y.Tempo}/{y.DoubleBar}";
            }
        }

        if (a.Tracks.Count != b.Tracks.Count)
        {
            return $"track count {a.Tracks.Count} vs {b.Tracks.Count}";
        }

        for (var t = 0; t < a.Tracks.Count; t++)
        {
            var diff = TrackDifference(a.Tracks[t], b.Tracks[t]);
            if (diff.Length > 0)
            {
                return $"track {t}: {diff}";
            }
        }

        return string.Empty;
    }

    private static string TrackDifference(Track a, Track b)
    {
        if (a.Name != b.Name || !a.Tuning.SequenceEqual(b.Tuning))
        {
            return "name/tuning";
        }

        if (a.Measures.Count != b.Measures.Count)
        {
            return $"measure count {a.Measures.Count} vs {b.Measures.Count}";
        }

        for (var m = 0; m < a.Measures.Count; m++)
        {
            var (x, y) = (a.Measures[m].Beats, b.Measures[m].Beats);
            if (x.Count != y.Count)
            {
                return $"measure {m}: beat count {x.Count} vs {y.Count}";
            }

            for (var i = 0; i < x.Count; i++)
            {
                var diff = BeatDifference(x[i], y[i]);
                if (diff.Length > 0)
                {
                    return $"measure {m} beat {i}: {diff}";
                }
            }
        }

        return string.Empty;
    }

    private static string BeatDifference(Beat a, Beat b)
    {
        if (a.Duration.Value != b.Duration.Value || a.Duration.Dotted != b.Duration.Dotted || a.Duration.Tuplet != b.Duration.Tuplet)
        {
            return "duration";
        }

        if (a.TempoChange != b.TempoChange)
        {
            return "tempo change";
        }

        if (a.Notes.Count != b.Notes.Count)
        {
            return $"note count {a.Notes.Count} vs {b.Notes.Count}";
        }

        for (var n = 0; n < a.Notes.Count; n++)
        {
            var (x, y) = (a.Notes[n], b.Notes[n]);
            var same = x.String == y.String && x.Fret == y.Fret && x.Tie == y.Tie && x.Vibrato == y.Vibrato
                && x.Hammer == y.Hammer && x.PalmMute == y.PalmMute && x.TremoloPicking == y.TremoloPicking
                && x.Dead == y.Dead && x.Ghost == y.Ghost && x.Slide == y.Slide && x.LetRing == y.LetRing
                && x.Staccato == y.Staccato && x.Harmonic == y.Harmonic
                && (x.Bend is null ? y.Bend is null : y.Bend is not null && x.Bend.SequenceEqual(y.Bend));
            if (!same)
            {
                return $"note {n} (string {x.String} fret {x.Fret})";
            }
        }

        return string.Empty;
    }
}
