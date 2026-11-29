using System.Text;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tex;

/// <summary>
/// Serializes one track as alphaTex (the subset accepted by <see cref="TexParser"/>). One bar per line, bars separated by
/// <c> |</c>. The output always parses back into a structurally identical track.
/// </summary>
public static class TexWriter
{
    public static string Write(Song song, Track track)
    {
        var text = new StringBuilder();
        var sticky = DurationValue.Quarter;
        var count = Math.Min(track.Measures.Count, song.Headers.Count);

        for (var m = 0; m < count; m++)
        {
            var header = song.Headers[m];
            var previous = m > 0 ? song.Headers[m - 1] : null;
            var parts = new List<string>();

            if (previous is null || header.TimeSignature != previous.TimeSignature)
            {
                parts.Add($"\\ts ({header.TimeSignature.Numerator} {header.TimeSignature.Denominator})");
            }

            if (previous is null || header.Tempo != previous.Tempo)
            {
                parts.Add($"\\tempo {header.Tempo}");
            }

            if (header.DoubleBar)
            {
                parts.Add("\\db");
            }

            var beats = track.Measures[m].Beats;
            foreach (var beat in beats)
            {
                if (beat.Duration.Value != sticky)
                {
                    sticky = beat.Duration.Value;
                    parts.Add($":{(int)sticky}");
                }

                parts.Add(WriteBeat(beat));
            }

            var last = m == count - 1;
            if (beats.Count == 0)
            {
                // A line comment swallows the rest of the line, so the separator goes on its own line.
                parts.Add("// empty");
                text.Append(string.Join(' ', parts));
                if (!last)
                {
                    text.Append("\n|\n");
                }
            }
            else
            {
                text.Append(string.Join(' ', parts));
                if (!last)
                {
                    text.Append(" |\n");
                }
            }
        }

        return text.ToString();
    }

    private static string WriteBeat(Beat beat)
    {
        var beatProps = new List<string>();
        if (beat.Duration.Dotted)
        {
            beatProps.Add("d");
        }

        if (beat.Duration.Tuplet is { } t)
        {
            beatProps.Add(Tuplet.IsSupported(t.Enters, t.Times) && IsShorthand(t) ? $"tu {t.Enters}" : $"tu ({t.Enters} {t.Times})");
        }

        if (beat.Notes.Count == 0)
        {
            return "r" + Braces(beatProps);
        }

        if (beat.Notes.Count == 1)
        {
            var props = beatProps.Concat(NoteProps(beat.Notes[0])).ToList();
            return WriteNote(beat.Notes[0]) + Braces(props);
        }

        var inner = string.Join(' ', beat.Notes.Select(n => WriteNote(n) + Braces(NoteProps(n))));
        return $"({inner})" + Braces(beatProps);
    }

    private static bool IsShorthand(Tuplet t) => t.Times == t.Enters switch
    {
        3 => 2,
        >= 5 and <= 7 => 4,
        >= 9 and <= 13 => 8,
        _ => 0,
    };

    private static string WriteNote(Note note) => note.Tie ? $"-.{note.String}" : $"{note.Fret}.{note.String}";

    private static string Braces(List<string> props) => props.Count == 0 ? "" : "{" + string.Join(' ', props) + "}";

    private static List<string> NoteProps(Note note)
    {
        var props = new List<string>();
        if (note.Vibrato)
        {
            props.Add("v");
        }

        if (note.Hammer)
        {
            props.Add("h");
        }

        if (note.PalmMute)
        {
            props.Add("pm");
        }

        if (note.Ghost)
        {
            props.Add("g");
        }

        if (note.Slide)
        {
            props.Add("sl");
        }

        if (note.LetRing)
        {
            props.Add("lr");
        }

        if (note.Staccato)
        {
            props.Add("st");
        }

        if (note.Harmonic == HarmonicKind.Natural)
        {
            props.Add("nh");
        }
        else if (note.Harmonic == HarmonicKind.Artificial)
        {
            props.Add("ah");
        }

        if (note.TremoloPicking is { } tp)
        {
            props.Add($"tp {tp}");
        }

        if (note.Bend is { Count: > 0 } bend)
        {
            props.Add("be (" + string.Join(' ', bend.Select(p => $"{p.Position * 5} {p.Value}")) + ")");
        }

        if (note.Dead)
        {
            props.Add("x");
        }

        return props;
    }
}
