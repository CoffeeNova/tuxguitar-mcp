using System.Text;
using TuxGuitar.Gp5.Model;
using TuxGuitar.Gp5.Tex;
using TuxGuitar.Gp5.Writing;

namespace TuxGuitar.Gp5.Editing;

public sealed class SongEditor
{
    public const int DefaultTempo = 120;
    private const int MaxTrackNameBytes = 40;
    private const int MaxTracks = 60;
    private const int MaxInfoTextBytes = 255;

    public Song Song { get; private set; } = new();

    public void NewSong(string? title, string? artist)
    {
        ValidateInfoText("title", title);
        ValidateInfoText("artist", artist);
        Song = new Song { Title = title ?? "", Artist = artist ?? "" };
    }

    public void SetSongInfo(string? title, string? artist)
    {
        ValidateInfoText("title", title);
        ValidateInfoText("artist", artist);
        if (title is not null)
        {
            Song.Title = title;
        }

        if (artist is not null)
        {
            Song.Artist = artist;
        }
    }

    public string CreateTrack(string name, IReadOnlyList<int> tuning)
    {
        if (Song.Tracks.Count >= MaxTracks)
        {
            throw new SongEditException($"The song already has {MaxTracks} tracks (allowed: at most {MaxTracks}).");
        }

        ValidateName(name);
        ValidateTuning(tuning);

        var track = new Track
        {
            Id = $"track-{Song.Tracks.Count + 1}",
            Name = name,
            Tuning = tuning.ToArray(),
            Measures = Song.Headers.Select(_ => new Measure()).ToList(),
        };
        Song.Tracks.Add(track);
        return track.Id;
    }

    public void SetTuning(string trackId, IReadOnlyList<int> tuning)
    {
        var track = GetTrack(trackId);
        ValidateTuning(tuning);

        for (var m = 0; m < track.Measures.Count; m++)
        {
            foreach (var note in track.Measures[m].Beats.SelectMany(b => b.Notes))
            {
                if (note.String > tuning.Count)
                {
                    throw new SongEditException(
                        $"Cannot set {tuning.Count} strings on {trackId}: measure {m} uses string {note.String}. Allowed: at least the highest used string.");
                }
            }
        }

        track.Tuning = tuning.ToArray();
    }

    public int AddMeasure(TimeSignature ts, int? tempo)
    {
        ValidateTimeSignature(ts);
        if (tempo is { } t)
        {
            ValidateTempo(t);
        }

        var resolved = tempo ?? (Song.Headers.Count > 0 ? Song.Headers[^1].Tempo : DefaultTempo);
        AppendMeasure(Song, ts, resolved);
        return Song.Headers.Count - 1;
    }

    public void SetTempo(int measureIndex, int bpm)
    {
        CheckMeasureIndex(measureIndex);
        ValidateTempo(bpm);
        Song.Headers[measureIndex].Tempo = bpm;
    }

    public IReadOnlyList<string> SetTimeSignature(int measureIndex, TimeSignature ts)
    {
        CheckMeasureIndex(measureIndex);
        ValidateTimeSignature(ts);
        Song.Headers[measureIndex].TimeSignature = ts;
        return OverfullWarnings(Song, measureIndex);
    }

    private static List<string> OverfullWarnings(Song song, int measureIndex)
    {
        var ts = song.Headers[measureIndex].TimeSignature;
        var warnings = new List<string>();
        foreach (var track in song.Tracks)
        {
            var filled = track.Measures[measureIndex].Filled;
            if (filled > ts.Length)
            {
                warnings.Add(
                    $"{track.Id} measure {measureIndex} is now overfull: holds {filled} of a whole note, {ts.Numerator}/{ts.Denominator} allows {ts.Length}.");
            }
        }

        return warnings;
    }

    public void ClearMeasure(string trackId, int measureIndex)
    {
        var track = GetTrack(trackId);
        CheckMeasureIndex(measureIndex);
        track.Measures[measureIndex].Beats.Clear();
    }

    public EditResult AddBeats(string trackId, int measureIndex, IReadOnlyList<Beat> beats)
    {
        GetTrack(trackId);
        CheckMeasureIndex(measureIndex);

        var clone = Song.DeepClone();
        var track = clone.Tracks.First(t => t.Id == trackId);

        var warnings = new List<string>();
        AppendBeats(clone, track, measureIndex, beats, warnings);

        Song = clone;
        return new EditResult(beats.Count, warnings, []);
    }

    public EditResult AddTex(string trackId, int startMeasure, string text)
    {
        GetTrack(trackId);
        var count = Song.Headers.Count;
        if (startMeasure < 0 || startMeasure > count)
        {
            throw new SongEditException(
                $"Start measure {startMeasure} is out of range (valid range 0..{count}; {count} appends after the last measure).");
        }

        IReadOnlyList<TexBar> bars;
        try
        {
            bars = TexParser.Parse(text);
        }
        catch (TexParseException ex)
        {
            throw new SongEditException(ex.Message);
        }

        var clone = Song.DeepClone();
        var track = clone.Tracks.First(t => t.Id == trackId);
        var warnings = new List<string>();
        var created = new List<int>();
        var added = 0;

        for (var k = 0; k < bars.Count; k++)
        {
            var bar = bars[k];
            var index = startMeasure + k;
            if (index == clone.Headers.Count)
            {
                var previous = clone.Headers.Count > 0 ? clone.Headers[^1] : null;
                AppendMeasure(clone, previous?.TimeSignature ?? new TimeSignature(4, 4), previous?.Tempo ?? DefaultTempo);
                created.Add(index);
            }

            var header = clone.Headers[index];
            if (bar.TimeSignature is { } ts)
            {
                ValidateTimeSignature(ts);
                var changed = header.TimeSignature != ts;
                header.TimeSignature = ts;
                if (changed)
                {
                    warnings.AddRange(OverfullWarnings(clone, index));
                }
            }

            if (bar.Tempo is { } tempo)
            {
                ValidateTempo(tempo);
                header.Tempo = tempo;
            }

            if (bar.DoubleBar)
            {
                header.DoubleBar = true;
            }

            AppendBeats(clone, track, index, bar.Beats, warnings);
            added += bar.Beats.Count;
        }

        Song = clone;
        return bars.Count == 0
            ? new EditResult(0, warnings, created)
            : new EditResult(added, warnings, created, startMeasure, startMeasure + bars.Count - 1);
    }

    /// <summary>Pads and writes the song as GP5. The in-memory song is not changed. The target is replaced only when the whole file was written.</summary>
    public SaveResult Save(string path)
    {
        // Path.GetFullPath rejects whitespace-only paths on Windows but accepts them on Unix, where they are valid file names.
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("The path is empty or whitespace.", nameof(path));
        }

        var (prepared, padded) = SavePreparation.Prepare(Song);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);

        var temp = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                Gp5Writer.Write(prepared, stream);
            }

            File.Move(temp, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }

        return new SaveResult(fullPath, padded);
    }

    private static void AppendMeasure(Song song, TimeSignature ts, int tempo)
    {
        song.Headers.Add(new MeasureHeader { TimeSignature = ts, Tempo = tempo });
        foreach (var track in song.Tracks)
        {
            track.Measures.Add(new Measure());
        }
    }

    /// <summary>Validates and appends beats to a measure of the (cloned) song. Overfull throws, underfull adds a warning (nothing is warned for an empty beat list).</summary>
    private static void AppendBeats(Song song, Track track, int measureIndex, IReadOnlyList<Beat> beats, List<string> warnings)
    {
        var measure = track.Measures[measureIndex];
        var ts = song.Headers[measureIndex].TimeSignature;
        var length = ts.Length;

        for (var i = 0; i < beats.Count; i++)
        {
            var beat = beats[i].DeepClone();
            var ordinal = i + 1;
            BeatValidator.ValidateAndResolve(track, measureIndex, beat, ordinal);

            var total = measure.Filled + beat.Duration.Length;
            if (total > length)
            {
                throw new SongEditException(
                    $"Beat {ordinal}: measure {measureIndex} of {track.Id} would be {total} long, time signature allows {ts.Numerator}/{ts.Denominator}.");
            }

            measure.Beats.Add(beat);
        }

        if (beats.Count > 0 && measure.Filled < length)
        {
            warnings.Add($"measure {measureIndex} of {track.Id} is short by {length - measure.Filled}");
        }
    }

    public Track GetTrack(string trackId)
    {
        var track = Song.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (track is null)
        {
            var range = Song.Tracks.Count == 0 ? "the song has no tracks" : $"valid ids: track-1..track-{Song.Tracks.Count}";
            throw new SongEditException($"Unknown track id '{trackId}' ({range}).");
        }

        return track;
    }

    internal void CheckMeasureIndex(int measureIndex)
    {
        var count = Song.Headers.Count;
        if (count == 0)
        {
            throw new SongEditException($"Measure index {measureIndex} is invalid: the song has no measures.");
        }

        if (measureIndex < 0 || measureIndex >= count)
        {
            throw new SongEditException($"Measure index {measureIndex} is out of range (valid range 0..{count - 1}).");
        }
    }

    private static void ValidateInfoText(string field, string? value)
    {
        if (value is null)
        {
            return;
        }

        var bytes = Encoding.UTF8.GetByteCount(value);
        if (bytes > MaxInfoTextBytes)
        {
            throw new SongEditException($"{field} is {bytes} UTF-8 bytes (allowed: at most {MaxInfoTextBytes}).");
        }
    }

    private static void ValidateName(string name)
    {
        var bytes = Encoding.UTF8.GetByteCount(name);
        if (bytes > MaxTrackNameBytes)
        {
            throw new SongEditException($"Track name is {bytes} UTF-8 bytes (allowed: at most {MaxTrackNameBytes}).");
        }
    }

    private static void ValidateTuning(IReadOnlyList<int> tuning)
    {
        if (tuning.Count is < 1 or > 7)
        {
            throw new SongEditException($"Tuning has {tuning.Count} strings (allowed: 1..7).");
        }

        for (var i = 0; i < tuning.Count; i++)
        {
            if (tuning[i] is < 0 or > 127)
            {
                throw new SongEditException($"Tuning pitch {tuning[i]} on string {i + 1} is out of range (allowed: 0..127).");
            }
        }
    }

    private static void ValidateTimeSignature(TimeSignature ts)
    {
        if (ts.Numerator is < 1 or > 32)
        {
            throw new SongEditException($"Time signature numerator {ts.Numerator} is out of range (allowed: 1..32).");
        }

        if (ts.Denominator is not (1 or 2 or 4 or 8 or 16 or 32))
        {
            throw new SongEditException($"Time signature {ts.Numerator}/{ts.Denominator} has an invalid denominator (allowed: 1, 2, 4, 8, 16, 32).");
        }
    }

    private static void ValidateTempo(int bpm)
    {
        if (bpm is < 1 or > 1000)
        {
            throw new SongEditException($"Tempo {bpm} is out of range (allowed: 1..1000).");
        }
    }
}
