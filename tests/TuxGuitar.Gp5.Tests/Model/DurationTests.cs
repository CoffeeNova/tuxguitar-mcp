using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tests.Model;

public class DurationTests
{
    [Fact]
    public void Quarter_IsOneQuarter()
    {
        Assert.Equal(new Fraction(1, 4), new BeatDuration(DurationValue.Quarter).Length);
    }

    [Fact]
    public void DottedQuarter_IsThreeEighths()
    {
        Assert.Equal(new Fraction(3, 8), new BeatDuration(DurationValue.Quarter, true).Length);
    }

    [Fact]
    public void EighthTriplet_IsOneTwelfth()
    {
        var duration = new BeatDuration(DurationValue.Eighth, false, new Tuplet(3, 2));
        Assert.Equal(new Fraction(1, 12), duration.Length);
    }

    [Fact]
    public void SixteenthSeptuplet_SevenFillAQuarter()
    {
        var duration = new BeatDuration(DurationValue.Sixteenth, false, new Tuplet(7, 4));
        var sum = Fraction.Zero;
        for (var i = 0; i < 7; i++)
        {
            sum += duration.Length;
        }

        Assert.Equal(new Fraction(1, 4), sum);
    }

    [Fact]
    public void Fraction_Normalizes()
    {
        Assert.Equal(new Fraction(1, 4), new Fraction(2, 8));
        Assert.Equal(new Fraction(-1, 4), new Fraction(1, -4));
        Assert.Equal(Fraction.Zero, default(Fraction));
        Assert.Equal("3/8", new Fraction(6, 16).ToString());
    }

    [Fact]
    public void Tuplet_IsSupported()
    {
        Assert.True(Tuplet.IsSupported(3, 2));
        Assert.True(Tuplet.IsSupported(13, 8));
        Assert.False(Tuplet.IsSupported(4, 3));
        Assert.False(Tuplet.IsSupported(1, 1));
    }

    [Fact]
    public void TimeSignature_ThreeFour_Length()
    {
        Assert.Equal(new Fraction(3, 4), new TimeSignature(3, 4).Length);
    }
}
