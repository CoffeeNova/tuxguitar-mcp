using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tests.Editing;

public class AddBeatsTests
{
    private static readonly int[] StandardTuning = [64, 59, 55, 50, 45, 40];
    private static readonly TimeSignature FourFour = new(4, 4);

    private static (SongEditor Editor, string Id) NewEditor(int measures = 1)
    {
        var editor = new SongEditor();
        var id = editor.CreateTrack("A", StandardTuning);
        for (var i = 0; i < measures; i++)
        {
            editor.AddMeasure(FourFour, null);
        }

        return (editor, id);
    }

    private static Beat B(DurationValue value, params (int String, int Fret)[] notes) => new()
    {
        Duration = new BeatDuration(value),
        Notes = notes.Select(n => new Note { String = n.String, Fret = n.Fret }).ToList(),
    };

    private static Beat Tied(DurationValue value, int str, int fret = -1) => new()
    {
        Duration = new BeatDuration(value),
        Notes = [new Note { String = str, Fret = fret, Tie = true }],
    };

    private static Beat[] Quarters(int count) =>
        Enumerable.Range(0, count).Select(_ => B(DurationValue.Quarter, (1, 0))).ToArray();

    [Fact]
    public void AddBeats_FullMeasure_NoWarnings()
    {
        var (editor, id) = NewEditor();

        var result = editor.AddBeats(id, 0, Quarters(4));

        Assert.Equal(4, result.Added);
        Assert.Empty(result.Warnings);
        Assert.Equal(4, editor.GetTrack(id).Measures[0].Beats.Count);
    }

    [Fact]
    public void AddBeats_Underfull_WarnsWithRemainder()
    {
        var (editor, id) = NewEditor();

        var result = editor.AddBeats(id, 0, [B(DurationValue.Half, (1, 0))]);

        var warning = Assert.Single(result.Warnings);
        Assert.Contains("1/2", warning);
        Assert.Contains("measure 0", warning);
        Assert.Contains("track-1", warning);
    }

    [Fact]
    public void AddBeats_Overfull_ThrowsAndChangesNothing()
    {
        var (editor, id) = NewEditor();
        editor.AddBeats(id, 0, Quarters(3));

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [B(DurationValue.Half, (1, 0))]));

        Assert.Contains("measure 0 of track-1 would be 5/4 long, time signature allows 4/4", ex.Message);
        Assert.Equal(3, editor.GetTrack(id).Measures[0].Beats.Count);
    }

    [Fact]
    public void AddBeats_StringOutsideTuning_Throws()
    {
        var (editor, id) = NewEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [B(DurationValue.Quarter, (7, 0))]));

        Assert.Contains("1..6", ex.Message);
        Assert.Contains("7", ex.Message);
        Assert.Empty(editor.GetTrack(id).Measures[0].Beats);
    }

    [Fact]
    public void AddBeats_FretOutOfRange_Throws()
    {
        var (editor, id) = NewEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [B(DurationValue.Quarter, (1, 31))]));

        Assert.Contains("31", ex.Message);
        Assert.Contains("0..30", ex.Message);
    }

    [Fact]
    public void AddBeats_TieResolvesFretAcrossBarline()
    {
        var (editor, id) = NewEditor(2);
        editor.AddBeats(id, 0, [B(DurationValue.Whole, (1, 9))]);

        editor.AddBeats(id, 1, [Tied(DurationValue.Whole, 1)]);

        var note = editor.GetTrack(id).Measures[1].Beats[0].Notes[0];
        Assert.Equal(9, note.Fret);
        Assert.True(note.Tie);
    }

    [Fact]
    public void AddBeats_TieWithMatchingExplicitFret_Ok()
    {
        var (editor, id) = NewEditor(2);
        editor.AddBeats(id, 0, [B(DurationValue.Whole, (1, 9))]);

        editor.AddBeats(id, 1, [Tied(DurationValue.Whole, 1, 9)]);

        Assert.Equal(9, editor.GetTrack(id).Measures[1].Beats[0].Notes[0].Fret);
    }

    [Fact]
    public void AddBeats_TieWithDifferingExplicitFret_Throws()
    {
        var (editor, id) = NewEditor(2);
        editor.AddBeats(id, 0, [B(DurationValue.Whole, (1, 9))]);

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 1, [Tied(DurationValue.Whole, 1, 7)]));

        Assert.Contains("9", ex.Message);
        Assert.Contains("7", ex.Message);
    }

    [Fact]
    public void AddBeats_TieWithoutPrevious_Throws()
    {
        var (editor, id) = NewEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [Tied(DurationValue.Quarter, 1)]));

        Assert.Contains("Beat 1", ex.Message);
        Assert.Contains("string 1", ex.Message);
    }

    [Fact]
    public void AddBeats_TieAfterRest_Throws()
    {
        var (editor, id) = NewEditor();
        editor.AddBeats(id, 0, [B(DurationValue.Quarter, (1, 5)), B(DurationValue.Quarter)]);

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [Tied(DurationValue.Quarter, 1)]));

        Assert.Contains("rest", ex.Message);
        Assert.Equal(2, editor.GetTrack(id).Measures[0].Beats.Count);
    }

    [Fact]
    public void AddBeats_TieSkipsBeatsOnOtherStrings()
    {
        var (editor, id) = NewEditor();

        editor.AddBeats(
            id,
            0,
            [B(DurationValue.Quarter, (3, 5)), B(DurationValue.Quarter, (2, 7)), Tied(DurationValue.Quarter, 3)]);

        var note = editor.GetTrack(id).Measures[0].Beats[2].Notes[0];
        Assert.Equal(5, note.Fret);
    }

    [Fact]
    public void AddBeats_TieWithNoNoteOnString_Throws()
    {
        var (editor, id) = NewEditor();
        editor.AddBeats(id, 0, [B(DurationValue.Quarter, (2, 7))]);

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [Tied(DurationValue.Quarter, 3)]));

        Assert.Contains("string 3", ex.Message);
    }

    [Fact]
    public void AddBeats_TieToBeatAddedEarlierInSameCall_Resolves()
    {
        var (editor, id) = NewEditor();

        editor.AddBeats(id, 0, [B(DurationValue.Quarter, (4, 12)), Tied(DurationValue.Quarter, 4)]);

        Assert.Equal(12, editor.GetTrack(id).Measures[0].Beats[1].Notes[0].Fret);
    }

    [Fact]
    public void AddBeats_ChordSortedByString()
    {
        var (editor, id) = NewEditor();

        editor.AddBeats(id, 0, [B(DurationValue.Whole, (1, 0), (3, 2), (2, 1))]);

        var strings = editor.GetTrack(id).Measures[0].Beats[0].Notes.Select(n => n.String);
        Assert.Equal([1, 2, 3], strings);
    }

    [Fact]
    public void AddBeats_DuplicateString_Throws()
    {
        var (editor, id) = NewEditor();

        var ex = Assert.Throws<SongEditException>(
            () => editor.AddBeats(id, 0, [B(DurationValue.Quarter, (2, 1), (2, 3))]));

        Assert.Contains("string 2", ex.Message);
    }

    [Fact]
    public void AddBeats_BendPositionsNotAscending_Throws()
    {
        var (editor, id) = NewEditor();
        var beat = B(DurationValue.Quarter, (1, 5));
        beat.Notes[0].Bend = [new BendPoint(6, 0), new BendPoint(6, 4)];

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [beat]));

        Assert.Contains("ascending", ex.Message);
    }

    [Fact]
    public void AddBeats_BendValue13_Throws()
    {
        var (editor, id) = NewEditor();
        var beat = B(DurationValue.Quarter, (1, 5));
        beat.Notes[0].Bend = [new BendPoint(0, 0), new BendPoint(6, 13)];

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [beat]));

        Assert.Contains("13", ex.Message);
        Assert.Contains("0..12", ex.Message);
    }

    [Fact]
    public void AddBeats_BendPositionOutOfRange_Throws()
    {
        var (editor, id) = NewEditor();
        var beat = B(DurationValue.Quarter, (1, 5));
        beat.Notes[0].Bend = [new BendPoint(13, 0)];

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [beat]));

        Assert.Contains("13", ex.Message);
        Assert.Contains("0..12", ex.Message);
    }

    [Fact]
    public void AddBeats_ValidBend_Ok()
    {
        var (editor, id) = NewEditor();
        var beat = B(DurationValue.Quarter, (1, 5));
        beat.Notes[0].Bend = [new BendPoint(0, 0), new BendPoint(6, 4), new BendPoint(12, 4)];

        editor.AddBeats(id, 0, [beat]);

        Assert.Equal(3, editor.GetTrack(id).Measures[0].Beats[0].Notes[0].Bend!.Count);
    }

    [Fact]
    public void AddBeats_TremoloPickingOutOfRange_Throws()
    {
        var (editor, id) = NewEditor();
        var beat = B(DurationValue.Quarter, (1, 5));
        beat.Notes[0].TremoloPicking = 4;

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [beat]));

        Assert.Contains("1..3", ex.Message);
    }

    [Fact]
    public void AddBeats_UnsupportedTuplet_Throws()
    {
        var (editor, id) = NewEditor();
        var beat = new Beat { Duration = new BeatDuration(DurationValue.Eighth, false, new Tuplet(4, 3)) };

        var ex = Assert.Throws<SongEditException>(() => editor.AddBeats(id, 0, [beat]));

        Assert.Contains("4:3", ex.Message);
    }

    [Fact]
    public void AddBeats_SupportedTuplet_Ok()
    {
        var (editor, id) = NewEditor();
        var beats = Enumerable.Range(0, 3)
            .Select(_ => new Beat { Duration = new BeatDuration(DurationValue.Quarter, false, new Tuplet(3, 2)) })
            .ToArray();

        var result = editor.AddBeats(id, 0, beats);

        Assert.Equal(3, result.Added);
        Assert.Contains("1/2", Assert.Single(result.Warnings));
    }

    [Fact]
    public void AddBeats_SecondCallFailing_KeepsFirstCall()
    {
        var (editor, id) = NewEditor();
        editor.AddBeats(id, 0, Quarters(2));

        Assert.Throws<SongEditException>(
            () => editor.AddBeats(id, 0, [B(DurationValue.Quarter, (1, 0)), B(DurationValue.Quarter, (1, 99))]));

        Assert.Equal(2, editor.GetTrack(id).Measures[0].Beats.Count);
        Assert.Equal(2, editor.Song.Tracks[0].Measures[0].Beats.Count);
    }

    [Fact]
    public void AddBeats_DoesNotMutateInputBeats()
    {
        var (editor, id) = NewEditor(2);
        editor.AddBeats(id, 0, [B(DurationValue.Whole, (1, 9))]);
        var tied = Tied(DurationValue.Whole, 1);

        editor.AddBeats(id, 1, [tied]);

        Assert.Equal(-1, tied.Notes[0].Fret);
    }

    [Fact]
    public void AddBeats_UnknownTrackOrMeasure_Throws()
    {
        var (editor, id) = NewEditor();

        Assert.Throws<SongEditException>(() => editor.AddBeats("track-9", 0, Quarters(1)));
        Assert.Throws<SongEditException>(() => editor.AddBeats(id, 5, Quarters(1)));
    }
}
