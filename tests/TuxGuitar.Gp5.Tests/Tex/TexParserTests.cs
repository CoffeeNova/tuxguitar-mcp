using TuxGuitar.Gp5.Model;
using TuxGuitar.Gp5.Tex;

namespace TuxGuitar.Gp5.Tests.Tex;

public class TexParserTests
{
    private static Beat SingleBeat(string text)
    {
        var bars = TexParser.Parse(text);
        var bar = Assert.Single(bars);
        return Assert.Single(bar.Beats);
    }

    private static Note SingleNote(string text) => Assert.Single(SingleBeat(text).Notes);

    [Fact]
    public void SingleNote_DefaultQuarter()
    {
        var beat = SingleBeat("5.3");

        Assert.Equal(new BeatDuration(DurationValue.Quarter), beat.Duration);
        var note = Assert.Single(beat.Notes);
        Assert.Equal(3, note.String);
        Assert.Equal(5, note.Fret);
        Assert.False(note.Tie);
    }

    [Fact]
    public void StickyDuration_AcrossBars()
    {
        var bars = TexParser.Parse(":8 1.1 2.1 | 3.1");

        Assert.Equal(2, bars.Count);
        var beats = bars.SelectMany(b => b.Beats).ToList();
        Assert.Equal(3, beats.Count);
        Assert.All(beats, b => Assert.Equal(DurationValue.Eighth, b.Duration.Value));
    }

    [Fact]
    public void BeatDurationOverride_DoesNotChangeSticky()
    {
        var beats = Assert.Single(TexParser.Parse(":8 1.1.4 2.1")).Beats;

        Assert.Equal(DurationValue.Quarter, beats[0].Duration.Value);
        Assert.Equal(DurationValue.Eighth, beats[1].Duration.Value);
    }

    [Fact]
    public void Rest()
    {
        var beat = SingleBeat("r.1");

        Assert.True(beat.IsRest);
        Assert.Equal(DurationValue.Whole, beat.Duration.Value);
    }

    [Fact]
    public void Rest_WithBeatProps()
    {
        var beat = SingleBeat("r.4{d}");

        Assert.True(beat.IsRest);
        Assert.Equal(new BeatDuration(DurationValue.Quarter, true), beat.Duration);
    }

    [Fact]
    public void Chord_WithNoteProps()
    {
        var beat = SingleBeat("(14.2 16.3{b (0 4)}).4{d}");

        Assert.Equal(new BeatDuration(DurationValue.Quarter, true), beat.Duration);
        Assert.Equal(2, beat.Notes.Count);
        var s2 = beat.Notes.Single(n => n.String == 2);
        var s3 = beat.Notes.Single(n => n.String == 3);
        Assert.Null(s2.Bend);
        Assert.Equal(new[] { new BendPoint(0, 0), new BendPoint(12, 4) }, s3.Bend);
    }

    [Fact]
    public void Chord_VibratoAfterParen_AppliesToAllNotes()
    {
        var beat = SingleBeat("(1.1 2.2){v}");

        Assert.All(beat.Notes, n => Assert.True(n.Vibrato));
    }

    [Fact]
    public void Tie_InChord()
    {
        var beat = SingleBeat("(-.2 -.3)");

        Assert.Equal(2, beat.Notes.Count);
        Assert.All(beat.Notes, n =>
        {
            Assert.True(n.Tie);
            Assert.Equal(-1, n.Fret);
        });
    }

    [Fact]
    public void SingleNote_MixedPropsAfterDuration()
    {
        var beat = SingleBeat("11.3.8{d b (0 4 4) v}");

        Assert.Equal(new BeatDuration(DurationValue.Eighth, true), beat.Duration);
        var note = Assert.Single(beat.Notes);
        Assert.Equal(new[] { new BendPoint(0, 0), new BendPoint(6, 4), new BendPoint(12, 4) }, note.Bend);
        Assert.True(note.Vibrato);
    }

    [Fact]
    public void SingleNote_PropsDirectlyAfterNote_ThenDuration()
    {
        var beat = SingleBeat("11.3{b (0 4 4)}.4{d}");

        Assert.Equal(new BeatDuration(DurationValue.Quarter, true), beat.Duration);
        Assert.Equal(3, beat.Notes[0].Bend!.Count);
    }

    [Fact]
    public void ChordBraces_RejectNoteProp()
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse("(1.1 2.2){h}"));
    }

    [Fact]
    public void ChordNote_RejectsBeatProp()
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse("(1.1{d} 2.2)"));
    }

    [Fact]
    public void Rest_RejectsNoteProp()
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse("r{v}"));
    }

    [Fact]
    public void Be_MapsOffsets()
    {
        var note = SingleNote("5.3{be (0 4 10 0 60 0)}");

        Assert.Equal(new[] { new BendPoint(0, 4), new BendPoint(2, 0), new BendPoint(12, 0) }, note.Bend);
        Assert.Throws<TexParseException>(() => TexParser.Parse("5.3{be (7 4)}"));
    }

    [Theory]
    [InlineData("5.3{be (65 4)}")]
    [InlineData("5.3{be (0 13)}")]
    [InlineData("5.3{be (0 4 5)}")]
    [InlineData("5.3{b (4)}")]
    [InlineData("5.3{b (0 13)}")]
    [InlineData("5.3{b (0 x)}")]
    [InlineData("5.3{b (0 -1)}")]
    [InlineData("5.3{b 4}")]
    public void BendErrors_Throw(string text)
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse(text));
    }

    [Fact]
    public void Tuplet_Simple_And_Explicit()
    {
        Assert.Equal(new Tuplet(3, 2), SingleBeat("5.3{tu 3}").Duration.Tuplet);
        Assert.Equal(new Tuplet(5, 4), SingleBeat("5.3{tu (5 4)}").Duration.Tuplet);
        Assert.Equal(new Tuplet(7, 4), SingleBeat("5.3{tu 7}").Duration.Tuplet);
        Assert.Equal(new Tuplet(11, 8), SingleBeat("5.3{tu 11}").Duration.Tuplet);
    }

    [Theory]
    [InlineData("5.3{tu 4}")]
    [InlineData("5.3{tu 8}")]
    [InlineData("5.3{tu 14}")]
    [InlineData("5.3{tu (4 3)}")]
    [InlineData("5.3{tu}")]
    public void UnsupportedTuplet_Throws(string text)
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse(text));
    }

    [Fact]
    public void Multiplier()
    {
        var beats = Assert.Single(TexParser.Parse(":16 7.3{tu 5}*5")).Beats;

        Assert.Equal(5, beats.Count);
        Assert.All(beats, b =>
        {
            Assert.Equal(DurationValue.Sixteenth, b.Duration.Value);
            Assert.Equal(new Tuplet(5, 4), b.Duration.Tuplet);
        });
        Assert.Equal(5, beats.Distinct().Count());
        Assert.Equal(5, beats.Select(b => b.Notes[0]).Distinct().Count());
    }

    [Fact]
    public void Multiplier_Zero_Throws()
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse("1.1*0"));
    }

    [Fact]
    public void Multiplier_AboveLimit_ThrowsWithPosition()
    {
        var ex = Assert.Throws<TexParseException>(() => TexParser.Parse("1.1 2.2*2049"));

        Assert.Contains("multiplier must be 1..2048", ex.Message);
        Assert.Equal(1, ex.Line);
        Assert.Equal(8, ex.Column);
    }

    [Fact]
    public void Multiplier_AtLimit_Parses()
    {
        var bar = Assert.Single(TexParser.Parse("1.1*2048"));

        Assert.Equal(2048, bar.Beats.Count);
    }

    [Theory]
    [InlineData("\\ts (4 64) 1.1")]
    [InlineData("\\ts (4 3) 1.1")]
    public void TimeSignature_UnsupportedDenominator_ThrowsWithPosition(string text)
    {
        var ex = Assert.Throws<TexParseException>(() => TexParser.Parse(text));

        Assert.Contains("\\ts", ex.Message);
        Assert.Equal(1, ex.Line);
        Assert.True(ex.Column > 1);
    }

    [Fact]
    public void Metadata_AtBarStart()
    {
        var bar = Assert.Single(TexParser.Parse("\\ts (3 4) \\tempo 140 \\db 1.1"));

        Assert.Equal(new TimeSignature(3, 4), bar.TimeSignature);
        Assert.Equal(140, bar.Tempo);
        Assert.True(bar.DoubleBar);
        Assert.Single(bar.Beats);
    }

    [Fact]
    public void Metadata_Defaults_WhenAbsent()
    {
        var bar = Assert.Single(TexParser.Parse("1.1"));

        Assert.Null(bar.TimeSignature);
        Assert.Null(bar.Tempo);
        Assert.False(bar.DoubleBar);
    }

    [Theory]
    [InlineData("1.1 \\tempo 100")]
    [InlineData("1.1 \\ts (3 4)")]
    [InlineData("1.1 \\db")]
    [InlineData("\\foo 1.1")]
    [InlineData("\\tempo 1.1")]
    [InlineData("\\ts (3) 1.1")]
    [InlineData("\\tempo 100 \\tempo 90 1.1")]
    public void Metadata_Invalid_Throws(string text)
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse(text));
    }

    [Fact]
    public void Metadata_MidBar_Throws()
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse("1.1 \\ts (3 4) 2.1"));
    }

    [Fact]
    public void UnknownProperty_Throws()
    {
        var ex = Assert.Throws<TexParseException>(() => TexParser.Parse("1.1\n2.2{zz}"));

        Assert.Equal(2, ex.Line);
        Assert.Equal(5, ex.Column);
        Assert.Contains("line 2, column 5", ex.Message);
        Assert.Contains("'zz'", ex.Message);
    }

    [Fact]
    public void EmptyBar_Throws()
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse("1.1 | | 2.1"));
    }

    [Fact]
    public void TrailingBar_CreatesNoEmptyBar()
    {
        Assert.Single(TexParser.Parse("1.1 |"));
    }

    [Fact]
    public void AttachedBars_Split()
    {
        var bars = TexParser.Parse("1.1|2.1");

        Assert.Equal(2, bars.Count);
    }

    [Fact]
    public void Comment_Ignored()
    {
        var bar = Assert.Single(TexParser.Parse("1.1 // note\n2.1"));

        Assert.Equal(2, bar.Beats.Count);
    }

    [Fact]
    public void CommentOnlyBar_IsEmptyMeasure()
    {
        var bars = TexParser.Parse("1.1.1 |\n// empty\n| 2.1.1");

        Assert.Equal(3, bars.Count);
        Assert.Empty(bars[1].Beats);
        Assert.Single(bars[0].Beats);
        Assert.Single(bars[2].Beats);
    }

    [Fact]
    public void Effects_AllFlags()
    {
        var n = SingleNote("5.3{v h pm g sl lr st nh}");
        Assert.True(n.Vibrato);
        Assert.True(n.Hammer);
        Assert.True(n.PalmMute);
        Assert.True(n.Ghost);
        Assert.True(n.Slide);
        Assert.True(n.LetRing);
        Assert.True(n.Staccato);
        Assert.Equal(HarmonicKind.Natural, n.Harmonic);

        var a = SingleNote("5.3{ah tp 2}");
        Assert.Equal(HarmonicKind.Artificial, a.Harmonic);
        Assert.Equal(2, a.TremoloPicking);

        var dead = SingleNote("0.3{x}");
        Assert.True(dead.Dead);
        Assert.Equal(0, dead.Fret);

        var dead2 = SingleNote("x.3");
        Assert.True(dead2.Dead);
        Assert.Equal(0, dead2.Fret);
        Assert.Equal(3, dead2.String);
    }

    [Theory]
    [InlineData("5.3{tp}")]
    [InlineData("5.3{tp 0}")]
    [InlineData("5.3{tp 4}")]
    [InlineData("5.3{tp v}")]
    [InlineData("5.3{nh ah}")]
    public void EffectErrors_Throw(string text)
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse(text));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("5.")]
    [InlineData("5.x")]
    [InlineData(":3 1.1")]
    [InlineData(":")]
    [InlineData("1.1.3")]
    [InlineData("1.1{v")]
    [InlineData("(1.1 2.2")]
    [InlineData("()")]
    [InlineData("1.1}")]
    [InlineData("rx")]
    [InlineData("99999999999.1")]
    [InlineData("hello")]
    public void MalformedInput_Throws(string text)
    {
        Assert.Throws<TexParseException>(() => TexParser.Parse(text));
    }

    [Fact]
    public void Acceptance_Snippet_Parses()
    {
        var text = ":8 10.2.4{d} 9.1 -.1.4 11.3{b (0 4 4)} -.3{b (4 4)}\n"
            + "-.2 (14.2 16.3{b (0 4)}).4{d} (-.2 -.3{b (4 4)}) (14.2 16.3{b (0 4)}).4{d}";

        var bar = Assert.Single(TexParser.Parse(text));

        Assert.Equal(9, bar.Beats.Count);
        Assert.True(bar.Beats[2].Notes[0].Tie);
    }
}
