using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;
using TuxGuitar.Gp5.Tests.Fixtures;
using TuxGuitar.Gp5.Tex;

namespace TuxGuitar.Gp5.Tests.Tex;

public class TexWriterTests
{
    private static readonly int[] StandardTuning = [64, 59, 55, 50, 45, 40];

    public static TheoryData<string> FixtureNames() => FixtureSongs.TheoryNames();

    private static SongEditor Build(string tex)
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("Guitar", StandardTuning);
        editor.AddTex(id, 0, tex);
        return editor;
    }

    /// <summary>Writes every track of <paramref name="song"/> as tex and re-adds it to a fresh song with the same tracks.</summary>
    private static Song RoundTrip(Song song)
    {
        var editor = new SongEditor();
        editor.NewSong(song.Title, song.Artist);
        var ids = song.Tracks.Select(t => editor.CreateTrack(t.Name, t.Tuning)).ToArray();
        for (var i = 0; i < ids.Length; i++)
        {
            editor.AddTex(ids[i], 0, TexWriter.Write(song, song.Tracks[i]));
        }

        return editor.Song;
    }

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public void RoundTrip_AllFixtureSongs(string name)
    {
        var original = FixtureSongs.Build(name);

        var copy = RoundTrip(original);

        Assert.Equal(string.Empty, SongCompare.Difference(original, copy));
    }

    [Fact]
    public void HeadersFixture_HasEmptyBassMeasures()
    {
        var song = FixtureSongs.Build("headers");

        Assert.Equal(4, song.Tracks[1].Measures.Count);
        Assert.Empty(song.Tracks[1].Measures[3].Beats);
        Assert.Contains("// empty", TexWriter.Write(song, song.Tracks[1]));
    }

    [Fact]
    public void CompareHelper_DetectsDifferences()
    {
        var original = FixtureSongs.Build("effects");
        Assert.Equal(string.Empty, SongCompare.Difference(original, original.DeepClone()));

        var fret = original.DeepClone();
        fret.Tracks[0].Measures[0].Beats[0].Notes[0].Fret++;
        Assert.NotEqual(string.Empty, SongCompare.Difference(original, fret));

        var flag = original.DeepClone();
        flag.Tracks[0].Measures[0].Beats[0].Notes[0].Vibrato = false;
        Assert.NotEqual(string.Empty, SongCompare.Difference(original, flag));

        var tempo = original.DeepClone();
        tempo.Headers[0].Tempo++;
        Assert.NotEqual(string.Empty, SongCompare.Difference(original, tempo));

        var duration = original.DeepClone();
        duration.Tracks[0].Measures[0].Beats[0].Duration = new BeatDuration(DurationValue.Sixteenth);
        Assert.NotEqual(string.Empty, SongCompare.Difference(original, duration));

        var bend = FixtureSongs.Build("bends");
        var bendCopy = bend.DeepClone();
        bendCopy.Tracks[0].Measures[0].Beats[0].Notes[0].Bend = [new BendPoint(0, 0), new BendPoint(12, 3)];
        Assert.NotEqual(string.Empty, SongCompare.Difference(bend, bendCopy));

        var beats = original.DeepClone();
        beats.Tracks[0].Measures[0].Beats.RemoveAt(0);
        Assert.NotEqual(string.Empty, SongCompare.Difference(original, beats));
    }

    [Fact]
    public void StickyDuration_Compact()
    {
        var editor = Build(":8 0.1 0.2 0.3 0.4");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Equal(1, tex.Split(":8").Length - 1);
        Assert.DoesNotContain(":4", tex);
        Assert.DoesNotContain("*", tex);
    }

    [Fact]
    public void LeadingQuarter_NeedsNoDuration()
    {
        var editor = Build("0.1 0.2");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.DoesNotContain(":", tex);
    }

    [Fact]
    public void StickyDuration_CarriesAcrossBars()
    {
        var editor = Build(":2 0.1 0.2 | 0.3 0.4");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Equal(1, tex.Split(":2").Length - 1);
        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, RoundTrip(editor.Song)));
    }

    [Fact]
    public void TiedNote_WrittenAsDash()
    {
        var editor = Build(":4 5.3 -.3");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Contains("-.3", tex);
        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, RoundTrip(editor.Song)));
    }

    [Fact]
    public void TiedNoteInChord_RoundTrips()
    {
        var editor = Build(":4 (5.3 7.2) (-.3 -.2){d}");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Contains("(-.2 -.3){d}", tex);
        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, RoundTrip(editor.Song)));
    }

    [Fact]
    public void EmptyInteriorMeasure_RoundTrips()
    {
        var editor = Build(":1 0.1 | :1 r | :1 0.2");
        editor.ClearMeasure("track-1", 1);

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Contains("// empty", tex);
        var copy = RoundTrip(editor.Song);
        Assert.Equal(3, copy.Headers.Count);
        Assert.Empty(copy.Tracks[0].Measures[1].Beats);
        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, copy));
    }

    [Fact]
    public void EmptyFirstAndLastMeasure_RoundTrip()
    {
        var editor = Build(":1 r | :1 0.2 | :1 r");
        editor.ClearMeasure("track-1", 0);
        editor.ClearMeasure("track-1", 2);

        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, RoundTrip(editor.Song)));
    }

    [Fact]
    public void Bend_ArbitraryPoints_RoundTrip()
    {
        var editor = Build(":4 7.3{be (0 0 15 2 60 4)} 7.3{be (0 0)} 7.3{b (0 4 4)}");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Contains("be (0 0 15 2 60 4)", tex);
        var copy = RoundTrip(editor.Song);
        Assert.Equal<IEnumerable<BendPoint>>(
            [new BendPoint(0, 0), new BendPoint(3, 2), new BendPoint(12, 4)],
            copy.Tracks[0].Measures[0].Beats[0].Notes[0].Bend!);
        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, copy));
    }

    [Fact]
    public void BendOnChordNote_RoundTrips()
    {
        var editor = Build(":4 (7.2 9.3{b (0 4)}) 5.1{be (5 1 55 12)}");

        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, RoundTrip(editor.Song)));
    }

    [Fact]
    public void TimeSignatureAndTempoChange_RoundTrip()
    {
        var editor = Build("\\tempo 100 \\ts (3 4) :2 0.1{d} | \\ts (7 8) \\tempo 90 :8 0.1*7 | :8 r*7 | \\db \\tempo 90 \\ts (4 4) :1 0.2");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        var lines = tex.Split('\n');
        Assert.StartsWith("\\ts (3 4) \\tempo 100", lines[0]);
        Assert.Contains("\\ts (7 8) \\tempo 90", lines[1]);
        Assert.DoesNotContain("\\ts", lines[2]);
        Assert.DoesNotContain("\\tempo", lines[2]);
        Assert.Contains("\\db", lines[3]);
        Assert.Contains("\\ts (4 4)", lines[3]);
        Assert.DoesNotContain("\\tempo", lines[3]);
        var copy = RoundTrip(editor.Song);
        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, copy));
    }

    [Fact]
    public void FirstBar_AlwaysHasTsAndTempo()
    {
        var editor = Build(":1 r");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.StartsWith("\\ts (4 4) \\tempo 120", tex);
    }

    [Fact]
    public void BeatAndNoteProperties_RoundTrip()
    {
        var editor = Build(
            ":8 5.3{v h pm g sl lr st tp 2 nh} 7.3{tu 3 d} (0.4{x} 5.5{ah v}){tu 5} r{d} 0.4{x} (5.3 7.2){tu (9 8)} :16 3.1");

        Assert.Equal(string.Empty, SongCompare.Difference(editor.Song, RoundTrip(editor.Song)));
    }

    [Fact]
    public void Output_ParsesWithParser()
    {
        var editor = Build(":4 (0.1 2.3) :8 r 3.1 | :2 5.2 r");

        var tex = TexWriter.Write(editor.Song, editor.Song.Tracks[0]);

        Assert.Equal(2, TexParser.Parse(tex).Count);
    }

    [Fact]
    public void TrackWithoutMeasures_WritesEmptyText()
    {
        var song = new Song();
        var track = new Track { Id = "track-1", Name = "T", Tuning = StandardTuning };
        song.Tracks.Add(track);

        Assert.Equal(string.Empty, TexWriter.Write(song, track));
    }
}
