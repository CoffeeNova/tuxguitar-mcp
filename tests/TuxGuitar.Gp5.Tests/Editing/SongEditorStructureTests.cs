using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tests.Editing;

public class SongEditorStructureTests
{
    private static readonly int[] StandardTuning = [64, 59, 55, 50, 45, 40];
    private static readonly TimeSignature FourFour = new(4, 4);

    [Fact]
    public void NewSong_ResetsState()
    {
        var editor = new SongEditor();
        editor.CreateTrack("Lead", StandardTuning);
        editor.AddMeasure(FourFour, null);

        editor.NewSong("T", "A");

        Assert.Empty(editor.Song.Tracks);
        Assert.Empty(editor.Song.Headers);
        Assert.Equal("T", editor.Song.Title);
        Assert.Equal("A", editor.Song.Artist);
    }

    [Fact]
    public void SetSongInfo_NullLeavesValueUnchanged()
    {
        var editor = new SongEditor();
        editor.NewSong("T", "A");

        editor.SetSongInfo(null, "B");

        Assert.Equal("T", editor.Song.Title);
        Assert.Equal("B", editor.Song.Artist);
    }

    [Fact]
    public void CreateTrack_SixtyFirstTrack_Throws()
    {
        var editor = new SongEditor();
        for (var i = 0; i < 60; i++)
        {
            editor.CreateTrack("T" + i, StandardTuning);
        }

        var ex = Assert.Throws<SongEditException>(() => editor.CreateTrack("one too many", StandardTuning));

        Assert.Contains("60", ex.Message);
        Assert.Equal(60, editor.Song.Tracks.Count);
    }

    [Fact]
    public void NewSong_TitleOver255Bytes_ThrowsNamingFieldAndKeepsSong()
    {
        var editor = new SongEditor();
        editor.NewSong("Keep", "Me");

        var ex = Assert.Throws<SongEditException>(() => editor.NewSong(new string('é', 128), null));

        Assert.Equal("title is 256 UTF-8 bytes (allowed: at most 255).", ex.Message);
        Assert.Equal("Keep", editor.Song.Title);
    }

    [Fact]
    public void NewSong_ArtistOver255Bytes_Throws()
    {
        var editor = new SongEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.NewSong(null, new string('a', 256)));

        Assert.Equal("artist is 256 UTF-8 bytes (allowed: at most 255).", ex.Message);
    }

    [Fact]
    public void SetSongInfo_Over255Bytes_ThrowsAndChangesNothing()
    {
        var editor = new SongEditor();
        editor.NewSong("T", "A");

        var ex = Assert.Throws<SongEditException>(() => editor.SetSongInfo("New", new string('a', 256)));

        Assert.StartsWith("artist is 256 UTF-8 bytes", ex.Message);
        Assert.Equal("T", editor.Song.Title);
    }

    [Fact]
    public void SetSongInfo_Exactly255Bytes_Accepted()
    {
        var editor = new SongEditor();

        editor.SetSongInfo(new string('a', 255), null);

        Assert.Equal(255, editor.Song.Title.Length);
    }

    [Fact]
    public void CreateTrack_ReturnsSequentialIds()
    {
        var editor = new SongEditor();

        Assert.Equal("track-1", editor.CreateTrack("A", StandardTuning));
        Assert.Equal("track-2", editor.CreateTrack("B", StandardTuning));
    }

    [Fact]
    public void CreateTrack_AfterMeasures_GetsEmptyMeasures()
    {
        var editor = new SongEditor();
        editor.AddMeasure(FourFour, null);
        editor.AddMeasure(FourFour, null);
        editor.AddMeasure(FourFour, null);

        var id = editor.CreateTrack("A", StandardTuning);

        var track = editor.GetTrack(id);
        Assert.Equal(3, track.Measures.Count);
        Assert.All(track.Measures, m => Assert.Empty(m.Beats));
    }

    [Fact]
    public void CreateTrack_CopiesTuning()
    {
        var editor = new SongEditor();
        var tuning = new[] { 64, 59 };

        var id = editor.CreateTrack("A", tuning);
        tuning[0] = 1;

        Assert.Equal([64, 59], editor.GetTrack(id).Tuning);
    }

    [Fact]
    public void AddMeasure_AddsToAllTracks()
    {
        var editor = new SongEditor();
        editor.CreateTrack("A", StandardTuning);
        editor.CreateTrack("B", StandardTuning);

        var index = editor.AddMeasure(FourFour, null);

        Assert.Equal(0, index);
        Assert.Single(editor.GetTrack("track-1").Measures);
        Assert.Single(editor.GetTrack("track-2").Measures);
    }

    [Fact]
    public void AddMeasure_InheritsTempo()
    {
        var editor = new SongEditor();

        editor.AddMeasure(FourFour, null);
        editor.AddMeasure(FourFour, 96);
        var index = editor.AddMeasure(FourFour, null);

        Assert.Equal(120, editor.Song.Headers[0].Tempo);
        Assert.Equal(96, editor.Song.Headers[1].Tempo);
        Assert.Equal(96, editor.Song.Headers[index].Tempo);
    }

    [Fact]
    public void AddMeasure_InvalidTimeSignature_Throws()
    {
        var editor = new SongEditor();

        var ex1 = Assert.Throws<SongEditException>(() => editor.AddMeasure(new TimeSignature(33, 4), null));
        var ex2 = Assert.Throws<SongEditException>(() => editor.AddMeasure(new TimeSignature(4, 3), null));
        var ex3 = Assert.Throws<SongEditException>(() => editor.AddMeasure(new TimeSignature(0, 4), null));

        Assert.Contains("33", ex1.Message);
        Assert.Contains("1..32", ex1.Message);
        Assert.Contains("4/3", ex2.Message);
        Assert.Contains("0", ex3.Message);
        Assert.Empty(editor.Song.Headers);
    }

    [Fact]
    public void AddMeasure_InvalidTempo_ThrowsAndChangesNothing()
    {
        var editor = new SongEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.AddMeasure(FourFour, 1001));

        Assert.Contains("1001", ex.Message);
        Assert.Contains("1..1000", ex.Message);
        Assert.Empty(editor.Song.Headers);
    }

    [Fact]
    public void SetTempo_And_SetTimeSignature_UpdateHeader()
    {
        var editor = new SongEditor();
        editor.AddMeasure(FourFour, null);

        editor.SetTempo(0, 90);
        var warnings = editor.SetTimeSignature(0, new TimeSignature(3, 4));

        Assert.Equal(90, editor.Song.Headers[0].Tempo);
        Assert.Equal(new TimeSignature(3, 4), editor.Song.Headers[0].TimeSignature);
        Assert.Empty(warnings);
    }

    [Fact]
    public void SetTempo_Zero_Throws()
    {
        var editor = new SongEditor();
        editor.AddMeasure(FourFour, null);

        var ex = Assert.Throws<SongEditException>(() => editor.SetTempo(0, 0));

        Assert.Contains("1..1000", ex.Message);
        Assert.Equal(120, editor.Song.Headers[0].Tempo);
    }

    [Fact]
    public void CreateTrack_TuningOf8Strings_Throws()
    {
        var editor = new SongEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.CreateTrack("A", [64, 59, 55, 50, 45, 40, 35, 30]));

        Assert.Contains("8", ex.Message);
        Assert.Contains("1..7", ex.Message);
        Assert.Empty(editor.Song.Tracks);
    }

    [Fact]
    public void CreateTrack_EmptyTuning_Throws()
    {
        var editor = new SongEditor();

        Assert.Throws<SongEditException>(() => editor.CreateTrack("A", []));
    }

    [Fact]
    public void CreateTrack_PitchOver127_Throws()
    {
        var editor = new SongEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.CreateTrack("A", [64, 128]));

        Assert.Contains("128", ex.Message);
        Assert.Contains("0..127", ex.Message);
    }

    [Fact]
    public void CreateTrack_NameOver40Utf8Bytes_Throws()
    {
        var editor = new SongEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.CreateTrack(new string('Ж', 21), StandardTuning));

        Assert.Contains("42", ex.Message);
        Assert.Contains("40", ex.Message);
    }

    [Fact]
    public void CreateTrack_Name20CyrillicLetters_Ok()
    {
        var editor = new SongEditor();

        var id = editor.CreateTrack(new string('Ж', 20), StandardTuning);

        Assert.Equal("track-1", id);
    }

    [Fact]
    public void SetTuning_ReplacesWithCopyAndValidates()
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("A", StandardTuning);
        var tuning = new[] { 40, 45, 50, 55 };

        editor.SetTuning(id, tuning);
        tuning[0] = 1;

        Assert.Equal([40, 45, 50, 55], editor.GetTrack(id).Tuning);
        Assert.Throws<SongEditException>(() => editor.SetTuning(id, [200]));
        Assert.Equal([40, 45, 50, 55], editor.GetTrack(id).Tuning);
    }

    [Fact]
    public void UnknownTrack_Throws()
    {
        var editor = new SongEditor();
        editor.CreateTrack("A", StandardTuning);
        editor.AddMeasure(FourFour, null);

        var ex1 = Assert.Throws<SongEditException>(() => editor.GetTrack("track-9"));
        var ex2 = Assert.Throws<SongEditException>(() => editor.SetTuning("track-9", StandardTuning));
        var ex3 = Assert.Throws<SongEditException>(() => editor.ClearMeasure("track-9", 0));

        Assert.Contains("track-9", ex1.Message);
        Assert.Contains("track-9", ex2.Message);
        Assert.Contains("track-9", ex3.Message);
    }

    [Fact]
    public void UnknownMeasure_Throws()
    {
        var editor = new SongEditor();
        editor.AddMeasure(FourFour, null);
        editor.AddMeasure(FourFour, null);
        editor.AddMeasure(FourFour, null);

        var ex = Assert.Throws<SongEditException>(() => editor.SetTempo(3, 100));
        var negative = Assert.Throws<SongEditException>(() => editor.SetTempo(-1, 100));

        Assert.Contains("3", ex.Message);
        Assert.Contains("0..2", ex.Message);
        Assert.Contains("0..2", negative.Message);
    }

    [Fact]
    public void UnknownMeasure_EmptySong_SaysNoMeasures()
    {
        var editor = new SongEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.SetTempo(0, 100));

        Assert.Contains("no measures", ex.Message);
    }

    [Fact]
    public void ClearMeasure_RemovesBeats()
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("A", StandardTuning);
        editor.AddMeasure(FourFour, null);
        var track = editor.GetTrack(id);
        track.Measures[0].Beats.Add(new Beat { Duration = new BeatDuration(DurationValue.Whole) });

        editor.ClearMeasure(id, 0);

        Assert.Empty(track.Measures[0].Beats);
    }

    [Fact]
    public void SetTuning_DroppingUsedString_Throws()
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("A", StandardTuning);
        editor.AddMeasure(FourFour, null);
        var beat = new Beat { Duration = new BeatDuration(DurationValue.Whole) };
        beat.Notes.Add(new Note { String = 6, Fret = 0 });
        editor.GetTrack(id).Measures[0].Beats.Add(beat);

        var ex = Assert.Throws<SongEditException>(() => editor.SetTuning(id, [64, 59, 55, 50]));

        Assert.Contains("6", ex.Message);
        Assert.Equal(6, editor.GetTrack(id).Tuning.Count);
    }

    [Fact]
    public void SetTimeSignature_MakingMeasureOverfull_Warns()
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("A", StandardTuning);
        editor.AddMeasure(FourFour, null);
        var measure = editor.GetTrack(id).Measures[0];
        for (var i = 0; i < 4; i++)
        {
            measure.Beats.Add(new Beat { Duration = new BeatDuration(DurationValue.Quarter) });
        }

        var warnings = editor.SetTimeSignature(0, new TimeSignature(3, 4));

        var warning = Assert.Single(warnings);
        Assert.Contains("track-1", warning);
        Assert.Contains("1/1", warning);
        Assert.Contains("3/4", warning);
    }

    [Fact]
    public void MeasureFilled_IsExactSumIncludingTuplets()
    {
        var measure = new Measure();
        for (var i = 0; i < 3; i++)
        {
            measure.Beats.Add(new Beat { Duration = new BeatDuration(DurationValue.Eighth, false, new Tuplet(3, 2)) });
        }

        Assert.Equal(new Fraction(1, 4), measure.Filled);
    }

    [Fact]
    public void DeepClone_IsIndependent()
    {
        var editor = new SongEditor();
        editor.NewSong("T", "A");
        var id = editor.CreateTrack("Lead", StandardTuning);
        editor.AddMeasure(FourFour, null);
        var beat = new Beat { Duration = new BeatDuration(DurationValue.Quarter) };
        beat.Notes.Add(new Note { String = 1, Fret = 5, Bend = [new BendPoint(0, 0), new BendPoint(12, 4)] });
        editor.GetTrack(id).Measures[0].Beats.Add(beat);

        var clone = editor.Song.DeepClone();
        clone.Tracks[0].Name = "Changed";
        clone.Tracks[0].Measures[0].Beats[0].Notes[0].Fret = 9;
        clone.Headers[0].Tempo = 50;
        clone.Title = "Other";

        var original = editor.GetTrack(id);
        Assert.Equal("Lead", original.Name);
        Assert.Equal(5, original.Measures[0].Beats[0].Notes[0].Fret);
        Assert.Equal(120, editor.Song.Headers[0].Tempo);
        Assert.Equal("T", editor.Song.Title);
        Assert.NotSame(original.Measures[0].Beats[0].Notes[0].Bend, clone.Tracks[0].Measures[0].Beats[0].Notes[0].Bend);
        Assert.NotSame(original.Tuning, clone.Tracks[0].Tuning);
        Assert.Equal(original.Tuning, clone.Tracks[0].Tuning);
    }
}
