using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tests.Editing;

public class AddTexTests
{
    private static readonly int[] StandardTuning = [64, 59, 55, 50, 45, 40];

    private static (SongEditor Editor, string Id) NewEditor(int measures = 0, int tracks = 1)
    {
        var editor = new SongEditor();
        var id = "";
        for (var i = 0; i < tracks; i++)
        {
            id = editor.CreateTrack("T" + i, StandardTuning);
        }

        for (var i = 0; i < measures; i++)
        {
            editor.AddMeasure(new TimeSignature(4, 4), null);
        }

        return (editor, id);
    }

    [Fact]
    public void AddTex_EmptySong_CreatesMeasures()
    {
        var (editor, id) = NewEditor();

        var result = editor.AddTex(id, 0, ":1 r | r");

        Assert.Equal(2, editor.Song.Headers.Count);
        Assert.Equal([0, 1], result.CreatedMeasures);
        Assert.Empty(result.Warnings);
        Assert.Equal(2, result.Added);
        Assert.Equal(0, result.FirstMeasure);
        Assert.Equal(1, result.LastMeasure);
    }

    [Fact]
    public void AddTex_MetadataSetsHeader()
    {
        var (editor, id) = NewEditor();

        var result = editor.AddTex(id, 0, "\\ts (3 4) \\tempo 96 :2 1.1{d}");

        Assert.Equal(new TimeSignature(3, 4), editor.Song.Headers[0].TimeSignature);
        Assert.Equal(96, editor.Song.Headers[0].Tempo);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void AddTex_TimeSignatureOnExistingMeasure_WarnsAboutOverfullOtherTrack()
    {
        var (editor, _) = NewEditor(1, 2);
        editor.AddTex("track-2", 0, ":4 1.1*4");

        var result = editor.AddTex("track-1", 0, "\\ts (3 4)");

        Assert.Equal(new TimeSignature(3, 4), editor.Song.Headers[0].TimeSignature);
        var warning = Assert.Single(result.Warnings);
        Assert.StartsWith("track-2 measure 0 is now overfull", warning);
    }

    [Fact]
    public void AddTex_SameTimeSignatureOnExistingMeasure_NoOverfullWarning()
    {
        var (editor, _) = NewEditor(1, 2);
        editor.AddTex("track-2", 0, ":4 1.1*4");

        var result = editor.AddTex("track-1", 0, "\\ts (4 4)");

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void AddTex_CreatedMeasureInheritsHeader()
    {
        var (editor, id) = NewEditor();

        editor.AddTex(id, 0, "\\ts (3 4) \\tempo 96 :2 r{d} | :2 r{d}");

        Assert.Equal(new TimeSignature(3, 4), editor.Song.Headers[1].TimeSignature);
        Assert.Equal(96, editor.Song.Headers[1].Tempo);
    }

    [Fact]
    public void AddTex_FirstCreatedMeasure_UsesDefaults()
    {
        var (editor, id) = NewEditor();

        editor.AddTex(id, 0, ":1 r");

        Assert.Equal(new TimeSignature(4, 4), editor.Song.Headers[0].TimeSignature);
        Assert.Equal(120, editor.Song.Headers[0].Tempo);
    }

    [Fact]
    public void AddTex_GapIndex_Throws()
    {
        var (editor, id) = NewEditor(2);

        var ex = Assert.Throws<SongEditException>(() => editor.AddTex(id, 3, ":1 r"));

        Assert.Contains("0..2", ex.Message);
        Assert.Equal(2, editor.Song.Headers.Count);
    }

    [Fact]
    public void AddTex_ErrorInLaterBar_LeavesSongUnchanged()
    {
        var (editor, id) = NewEditor();
        var text = ":1 r | :1 r | :1 r | :1 r | :4 r r r r r | :1 r | :1 r | :1 r";

        Assert.Throws<SongEditException>(() => editor.AddTex(id, 0, text));

        Assert.Empty(editor.Song.Headers);
        Assert.Empty(editor.GetTrack(id).Measures);
    }

    [Fact]
    public void AddTex_TieAcrossCalls()
    {
        var (editor, id) = NewEditor();
        editor.AddTex(id, 0, "9.1.1");

        editor.AddTex(id, 1, "-.1.1");

        var note = editor.GetTrack(id).Measures[1].Beats[0].Notes[0];
        Assert.Equal(9, note.Fret);
    }

    [Fact]
    public void AddTex_OtherTracksGetEmptyMeasures()
    {
        var (editor, _) = NewEditor(tracks: 2);

        editor.AddTex("track-2", 0, ":1 r | :1 r | :1 r");

        Assert.Equal(3, editor.GetTrack("track-1").Measures.Count);
        Assert.All(editor.GetTrack("track-1").Measures, m => Assert.Empty(m.Beats));
    }

    [Fact]
    public void AddTex_ParseError_HasPosition()
    {
        var (editor, id) = NewEditor();

        var ex = Assert.Throws<SongEditException>(() => editor.AddTex(id, 0, ":4 1.1 @"));

        Assert.Contains("line 1, column", ex.Message);
    }

    [Fact]
    public void AddTex_Underfull_Warns()
    {
        var (editor, id) = NewEditor();

        var result = editor.AddTex(id, 0, ":4 r r");

        Assert.Single(result.Warnings);
        Assert.Contains("measure 0", result.Warnings[0]);
    }

    [Fact]
    public void AddTex_AppendsToExistingContent()
    {
        var (editor, id) = NewEditor(1);
        editor.AddTex(id, 0, ":2 r");

        var result = editor.AddTex(id, 0, ":2 r");

        Assert.Empty(result.Warnings);
        Assert.Equal(2, editor.GetTrack(id).Measures[0].Beats.Count);
    }

    [Fact]
    public void AddTex_MetadataOnExistingMeasure_ChangesHeader()
    {
        var (editor, id) = NewEditor(1);

        var result = editor.AddTex(id, 0, "\\ts (3 4) :4 r r r");

        Assert.Equal(new TimeSignature(3, 4), editor.Song.Headers[0].TimeSignature);
        Assert.Empty(result.CreatedMeasures);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void AddTex_Overfull_Throws()
    {
        var (editor, id) = NewEditor(1);

        Assert.Throws<SongEditException>(() => editor.AddTex(id, 0, ":4 r r r r r"));

        Assert.Empty(editor.GetTrack(id).Measures[0].Beats);
    }

    [Fact]
    public void AddTex_EmptyBar_OccupiesMeasureWithoutWarning()
    {
        var (editor, id) = NewEditor();

        var result = editor.AddTex(id, 0, ":1 r | // nothing");

        Assert.Equal(2, editor.Song.Headers.Count);
        Assert.Empty(result.Warnings);
    }
}
