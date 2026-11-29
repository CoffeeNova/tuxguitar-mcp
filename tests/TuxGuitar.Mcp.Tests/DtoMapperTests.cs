using System.Text.Json;
using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;
using TuxGuitar.Mcp.Dto;

namespace TuxGuitar.Mcp.Tests;

public class DtoMapperTests
{
    private static BeatDto Beat(NoteDto note) => new("quarter", null, null, [note]);

    private static NoteDto Note(string? bendJson = null, int? semitones = null) =>
        new(1, 5, null, null, null, null, null, null, null, null, null, null, null, semitones,
            bendJson is null ? null : JsonDocument.Parse(bendJson).RootElement.Clone());

    private static BendPoint[] Points(params (int, int)[] points) => points.Select(p => new BendPoint(p.Item1, p.Item2)).ToArray();

    [Theory]
    [InlineData("\"full\"", new[] { 0, 0, 6, 4, 12, 4 })]
    [InlineData("\"full-release\"", new[] { 0, 0, 4, 4, 8, 4, 12, 0 })]
    [InlineData("\"hold\"", new[] { 0, 4, 12, 4 })]
    [InlineData("\"release\"", new[] { 0, 4, 6, 0, 12, 0 })]
    [InlineData("{\"points\":[{\"position\":0,\"value\":0},{\"position\":12,\"value\":2}]}", new[] { 0, 0, 12, 2 })]
    public void DtoMapper_BendShorthands(string bendJson, int[] flat)
    {
        var beat = DtoMapper.ToBeat(Beat(Note(bendJson)));

        var expected = Enumerable.Range(0, flat.Length / 2).Select(i => new BendPoint(flat[2 * i], flat[2 * i + 1])).ToArray();
        Assert.Equal(expected, beat.Notes[0].Bend);
    }

    [Fact]
    public void DtoMapper_BendSemitones_MapsToTwoPoints()
    {
        var beat = DtoMapper.ToBeat(Beat(Note(semitones: 2)));

        Assert.Equal(Points((0, 0), (12, 4)), beat.Notes[0].Bend);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    [InlineData(1073741825)]
    public void DtoMapper_BendSemitonesOutOfRange_ThrowsBeforeMultiplying(int semitones)
    {
        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(Beat(Note(semitones: semitones))));

        Assert.Contains("bendSemitones", ex.Message);
        Assert.Contains("0..6", ex.Message);
    }

    [Fact]
    public void DtoMapper_BendSemitonesMaximum_Accepted()
    {
        var beat = DtoMapper.ToBeat(Beat(Note(semitones: 6)));

        Assert.Equal(Points((0, 0), (12, 12)), beat.Notes[0].Bend);
    }

    [Fact]
    public void DtoMapper_NullNote_ThrowsNamingIndex()
    {
        var dto = new BeatDto("quarter", null, null, [new NoteDto(1, 5), null!]);

        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(dto));

        Assert.Contains("notes[1]", ex.Message);
    }

    [Fact]
    public void DtoMapper_NullBeatInList_ThrowsNamingIndex()
    {
        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeats([Beat(Note()), null!]));

        Assert.Contains("beats[1]", ex.Message);
    }

    [Fact]
    public void DtoMapper_MissingNotes_IsRest()
    {
        var beat = DtoMapper.ToBeat(new BeatDto("quarter"));

        Assert.True(beat.IsRest);
    }

    [Fact]
    public void DtoMapper_BendAndSemitones_Throws()
    {
        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(Beat(Note("\"full\"", 2))));

        Assert.Contains("bendSemitones", ex.Message);
    }

    [Fact]
    public void DtoMapper_UnknownBendShorthand_ThrowsNamingValue()
    {
        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(Beat(Note("\"wobble\""))));

        Assert.Contains("wobble", ex.Message);
        Assert.Contains("full-release", ex.Message);
    }

    [Fact]
    public void DtoMapper_BendObjectWithoutPoints_Throws()
    {
        Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(Beat(Note("{\"pts\":[]}"))));
    }

    [Fact]
    public void DtoMapper_MapsDurationDotTupletAndFlags()
    {
        var dto = new BeatDto("16th", true, [3, 2],
        [
            new NoteDto(2, 7, false, true, true, true, true, true, true, true, true, true, "artificial", null, null),
        ]);

        var beat = DtoMapper.ToBeat(dto);

        Assert.Equal(new BeatDuration(DurationValue.Sixteenth, true, new Tuplet(3, 2)), beat.Duration);
        var note = beat.Notes[0];
        Assert.Equal(2, note.String);
        Assert.Equal(7, note.Fret);
        Assert.True(note.Vibrato && note.Hammer && note.PalmMute && note.Dead && note.Ghost && note.Slide && note.LetRing && note.Staccato);
        Assert.Equal(2, note.TremoloPicking);
        Assert.Equal(HarmonicKind.Artificial, note.Harmonic);
    }

    [Fact]
    public void DtoMapper_TiedNoteWithoutFret_UsesParserConvention()
    {
        var beat = DtoMapper.ToBeat(Beat(new NoteDto(3, null, true, null, null, null, null, null, null, null, null, null, null, null, null)));

        Assert.True(beat.Notes[0].Tie);
        Assert.Equal(-1, beat.Notes[0].Fret);
    }

    [Fact]
    public void DtoMapper_NonTiedNoteWithoutFret_Throws()
    {
        var ex = Assert.Throws<SongEditException>(() =>
            DtoMapper.ToBeat(Beat(new NoteDto(3, null, null, null, null, null, null, null, null, null, null, null, null, null, null))));

        Assert.Contains("fret", ex.Message);
    }

    [Fact]
    public void DtoMapper_NoNotes_IsRest()
    {
        var beat = DtoMapper.ToBeat(new BeatDto("half", null, null, []));

        Assert.True(beat.IsRest);
        Assert.Equal(DurationValue.Half, beat.Duration.Value);
    }

    [Theory]
    [InlineData("quarterr")]
    [InlineData("")]
    public void DtoMapper_BadDuration_ThrowsListingAllowed(string duration)
    {
        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(new BeatDto(duration, null, null, [])));

        Assert.Contains($"'{duration}'", ex.Message);
        Assert.Contains("whole", ex.Message);
        Assert.Contains("64th", ex.Message);
    }

    [Fact]
    public void DtoMapper_BadHarmonic_ThrowsListingAllowed()
    {
        var note = new NoteDto(1, 5, null, null, null, null, null, null, null, null, null, null, "pinch", null, null);

        var ex = Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(Beat(note)));

        Assert.Contains("'pinch'", ex.Message);
        Assert.Contains("natural", ex.Message);
        Assert.Contains("artificial", ex.Message);
    }

    [Fact]
    public void DtoMapper_BadTupletShape_Throws()
    {
        Assert.Throws<SongEditException>(() => DtoMapper.ToBeat(new BeatDto("quarter", null, [3], [])));
    }
}
