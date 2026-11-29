using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;
using TuxGuitar.Gp5.Writing;

namespace TuxGuitar.Gp5.Tests.Writing;

public class SavePreparationTests
{
    private static readonly int[] StandardTuning = [64, 59, 55, 50, 45, 40];
    private static readonly TimeSignature FourFour = new(4, 4);

    private static (SongEditor Editor, string Id) NewEditor(int measures = 1, int? tempo = null)
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("A", StandardTuning);
        for (var i = 0; i < measures; i++)
        {
            editor.AddMeasure(FourFour, tempo);
        }

        return (editor, id);
    }

    private static Beat B(BeatDuration duration, bool rest = false) => new()
    {
        Duration = duration,
        Notes = rest ? [] : [new Note { String = 1, Fret = 0 }],
    };

    private static Beat Quarter() => B(new BeatDuration(DurationValue.Quarter));

    [Fact]
    public void Prepare_EmptyMeasure_GetsWholeRest()
    {
        var (editor, _) = NewEditor();

        var (prepared, padded) = SavePreparation.Prepare(editor.Song);

        var beat = Assert.Single(prepared.Tracks[0].Measures[0].Beats);
        Assert.True(beat.IsRest);
        Assert.Equal(new BeatDuration(DurationValue.Whole), beat.Duration);
        var entry = Assert.Single(padded);
        Assert.Equal(new PaddedMeasure("track-1", 0, new Fraction(1, 1)), entry);
    }

    [Fact]
    public void Prepare_ShortBySevenSixteenths_PadsDottedQuarterThenSixteenth()
    {
        var (editor, id) = NewEditor();
        editor.AddBeats(id, 0, [B(new BeatDuration(DurationValue.Half)), B(new BeatDuration(DurationValue.Sixteenth))]);

        var (prepared, padded) = SavePreparation.Prepare(editor.Song);

        var beats = prepared.Tracks[0].Measures[0].Beats;
        Assert.Equal(4, beats.Count);
        Assert.Equal(new BeatDuration(DurationValue.Quarter, true), beats[2].Duration);
        Assert.Equal(new BeatDuration(DurationValue.Sixteenth), beats[3].Duration);
        Assert.True(beats[2].IsRest);
        Assert.True(beats[3].IsRest);
        Assert.Equal(new Fraction(7, 16), Assert.Single(padded).Added);
    }

    [Fact]
    public void Prepare_UnpaddableRemainder_Throws()
    {
        var (editor, id) = NewEditor();
        editor.AddBeats(id, 0, [B(new BeatDuration(DurationValue.Eighth, false, new Tuplet(3, 2)))]);

        var ex = Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        Assert.Contains("track-1", ex.Message);
        Assert.Contains("measure 0", ex.Message);
    }

    [Fact]
    public void Prepare_Overfull_ThrowsListingAll()
    {
        var (editor, id) = NewEditor(2);
        editor.AddBeats(id, 0, [Quarter(), Quarter(), Quarter(), Quarter()]);
        editor.AddBeats(id, 1, [Quarter(), Quarter(), Quarter(), Quarter()]);
        editor.SetTimeSignature(0, new TimeSignature(3, 4));
        editor.SetTimeSignature(1, new TimeSignature(3, 4));

        var ex = Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        Assert.Contains("track-1 measure 0", ex.Message);
        Assert.Contains("track-1 measure 1", ex.Message);
    }

    [Fact]
    public void Prepare_NoTrackOrNoMeasure_Throws()
    {
        Assert.Throws<SongEditException>(() => SavePreparation.Prepare(new Song()));

        var editor = new SongEditor();
        editor.CreateTrack("A", StandardTuning);
        Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        var onlyMeasure = new SongEditor();
        onlyMeasure.AddMeasure(FourFour, null);
        Assert.Throws<SongEditException>(() => SavePreparation.Prepare(onlyMeasure.Song));
    }

    [Fact]
    public void Prepare_DoesNotMutateOriginal()
    {
        var (editor, _) = NewEditor(2, 100);
        editor.SetTempo(1, 140);

        var (prepared, _) = SavePreparation.Prepare(editor.Song);

        Assert.NotSame(editor.Song, prepared);
        Assert.All(editor.Song.Tracks[0].Measures, m => Assert.Empty(m.Beats));
    }

    [Fact]
    public void Prepare_TempoChange_OnFirstTrackFirstBeat()
    {
        var (editor, id) = NewEditor(2, 100);
        editor.SetTempo(1, 140);
        editor.AddBeats(id, 1, [Quarter()]);

        var (prepared, _) = SavePreparation.Prepare(editor.Song);

        Assert.Null(prepared.Tracks[0].Measures[0].Beats[0].TempoChange);
        Assert.Equal(140, prepared.Tracks[0].Measures[1].Beats[0].TempoChange);
        Assert.Null(prepared.Tracks[0].Measures[1].Beats[1].TempoChange);
        Assert.Null(editor.Song.Tracks[0].Measures[1].Beats[0].TempoChange);
    }

    [Fact]
    public void Prepare_UnchangedTempo_SetsNoTempoChange()
    {
        var (editor, _) = NewEditor(2, 100);

        var (prepared, _) = SavePreparation.Prepare(editor.Song);

        Assert.All(prepared.Tracks[0].Measures, m => Assert.All(m.Beats, b => Assert.Null(b.TempoChange)));
    }

    [Fact]
    public void Prepare_TieLosesPredecessorAfterClearMeasure_Throws()
    {
        var (editor, id) = NewEditor(2);
        editor.AddTex(id, 0, ":4 5.3 5.4 5.4 5.4 | -.3 r r r");
        editor.ClearMeasure(id, 0);

        var ex = Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        Assert.Equal("Cannot save, broken ties: track-1 measure 1: tie on string 3 has no note to continue.", ex.Message);
    }

    [Fact]
    public void Prepare_TiedFretDiffersAfterEarlierMeasureChanged_Throws()
    {
        var (editor, id) = NewEditor(2);
        editor.AddTex(id, 0, ":4 r r r 5.3 | -.3 r r r");
        editor.ClearMeasure(id, 0);
        editor.AddBeats(id, 0, [Rest(), Rest(), Rest(), B(DurationValue.Quarter, 3, 7)]);

        var ex = Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        Assert.Equal(
            "Cannot save, broken ties: track-1 measure 1: tied fret 5 differs from the previous note's fret 7 on string 3.",
            ex.Message);
    }

    [Fact]
    public void Prepare_TieAcrossEmptyMeasure_Throws()
    {
        var (editor, id) = NewEditor(3);
        editor.AddTex(id, 0, ":1 5.3");
        editor.AddTex(id, 2, ":1 -.3");

        var ex = Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        Assert.Contains("track-1 measure 2: tie on string 3 has no note to continue", ex.Message);
    }

    [Fact]
    public void Prepare_TieAcrossBarline_Saves()
    {
        var (editor, id) = NewEditor(2);
        editor.AddTex(id, 0, ":4 r r r 5.3 | -.3 r r r");

        var (prepared, _) = SavePreparation.Prepare(editor.Song);

        Assert.True(prepared.Tracks[0].Measures[1].Beats[0].Notes[0].Tie);
    }

    [Fact]
    public void Prepare_SeveralBrokenTies_AreAllReported()
    {
        var (editor, id) = NewEditor(2);
        editor.AddTex(id, 0, ":1 (5.3 5.2) | :1 (-.3 -.2)");
        editor.ClearMeasure(id, 0);

        var ex = Assert.Throws<SongEditException>(() => SavePreparation.Prepare(editor.Song));

        Assert.Contains("track-1 measure 1: tie on string 2", ex.Message);
        Assert.Contains("track-1 measure 1: tie on string 3", ex.Message);
    }

    private static Beat B(DurationValue value, int str, int fret) => new()
    {
        Duration = new BeatDuration(value),
        Notes = [new Note { String = str, Fret = fret }],
    };

    private static Beat Rest() => new() { Duration = new BeatDuration(DurationValue.Quarter) };

    [Fact]
    public void Save_WritesFileAndReportsPadding()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tgmcp-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (editor, _) = NewEditor();
            var path = Path.Combine(dir, "sub", "song.gp5");

            var result = editor.Save(path);

            Assert.Equal(Path.GetFullPath(path), result.Path);
            Assert.True(File.Exists(path));
            Assert.Single(Directory.GetFiles(Path.Combine(dir, "sub")));
            using var expected = new MemoryStream();
            Gp5Writer.Write(SavePreparation.Prepare(editor.Song).Prepared, expected);
            Assert.Equal(expected.ToArray(), File.ReadAllBytes(path));
            Assert.Equal(new PaddedMeasure("track-1", 0, new Fraction(1, 1)), Assert.Single(result.Padded));
            Assert.Empty(editor.Song.Tracks[0].Measures[0].Beats);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    public void Save_Failure_WritesNoFileAndKeepsExistingTarget()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tgmcp-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "song.gp5");
            File.WriteAllText(path, "original");
            var (editor, id) = NewEditor();
            editor.AddBeats(id, 0, [Quarter(), Quarter(), Quarter(), Quarter()]);
            editor.SetTimeSignature(0, new TimeSignature(3, 4));

            Assert.Throws<SongEditException>(() => editor.Save(path));

            Assert.Equal("original", File.ReadAllText(path));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
