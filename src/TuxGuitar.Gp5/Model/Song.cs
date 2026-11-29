namespace TuxGuitar.Gp5.Model;

public enum HarmonicKind
{
    None,
    Natural,
    Artificial,
}

/// <summary>Bend point: position 0..12, value 0..12 in quarter tones (full step = 4).</summary>
public readonly record struct BendPoint(int Position, int Value);

public sealed class Note
{
    /// <summary>1-based string number, string 1 is the highest.</summary>
    public int String { get; set; }

    /// <summary>Fret. A tied note may carry -1 until the validator resolves it.</summary>
    public int Fret { get; set; }

    public bool Tie { get; set; }

    public bool Vibrato { get; set; }

    public bool Hammer { get; set; }

    public bool PalmMute { get; set; }

    /// <summary>GP5 value: 1 = eighth, 2 = 16th, 3 = 32nd.</summary>
    public int? TremoloPicking { get; set; }

    public bool Dead { get; set; }

    public bool Ghost { get; set; }

    public bool Slide { get; set; }

    public bool LetRing { get; set; }

    public bool Staccato { get; set; }

    public HarmonicKind Harmonic { get; set; }

    public IReadOnlyList<BendPoint>? Bend { get; set; }

    public Note DeepClone()
    {
        var clone = (Note)MemberwiseClone();
        clone.Bend = Bend?.ToArray();
        return clone;
    }
}

public sealed class Beat
{
    public BeatDuration Duration { get; set; } = new(DurationValue.Quarter);

    public List<Note> Notes { get; set; } = [];

    public bool IsRest => Notes.Count == 0;

    /// <summary>Set only by save preparation.</summary>
    public int? TempoChange { get; set; }

    public Beat DeepClone() => new()
    {
        Duration = Duration,
        Notes = Notes.Select(n => n.DeepClone()).ToList(),
        TempoChange = TempoChange,
    };
}

public sealed class Measure
{
    public List<Beat> Beats { get; set; } = [];

    /// <summary>Exact sum of beat lengths in whole notes.</summary>
    public Fraction Filled => Beats.Aggregate(Fraction.Zero, (sum, beat) => sum + beat.Duration.Length);

    public Measure DeepClone() => new() { Beats = Beats.Select(b => b.DeepClone()).ToList() };
}

public sealed class MeasureHeader
{
    public TimeSignature TimeSignature { get; set; }

    public int Tempo { get; set; }

    public bool DoubleBar { get; set; }

    public MeasureHeader DeepClone() => (MeasureHeader)MemberwiseClone();
}

public sealed class Track
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>MIDI pitches, string 1 (index 0) is the highest.</summary>
    public IReadOnlyList<int> Tuning { get; set; } = [];

    public List<Measure> Measures { get; set; } = [];

    public Track DeepClone() => new()
    {
        Id = Id,
        Name = Name,
        Tuning = Tuning.ToArray(),
        Measures = Measures.Select(m => m.DeepClone()).ToList(),
    };
}

public sealed class Song
{
    public string Title { get; set; } = "";

    public string Artist { get; set; } = "";

    public List<MeasureHeader> Headers { get; set; } = [];

    public List<Track> Tracks { get; set; } = [];

    public Song DeepClone() => new()
    {
        Title = Title,
        Artist = Artist,
        Headers = Headers.Select(h => h.DeepClone()).ToList(),
        Tracks = Tracks.Select(t => t.DeepClone()).ToList(),
    };
}
