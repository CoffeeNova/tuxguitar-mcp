namespace TuxGuitar.Gp5.Model;

public enum DurationValue
{
    Whole = 1,
    Half = 2,
    Quarter = 4,
    Eighth = 8,
    Sixteenth = 16,
    ThirtySecond = 32,
    SixtyFourth = 64,
}

public readonly record struct Tuplet(int Enters, int Times)
{
    public static bool IsSupported(int enters, int times) => (enters, times) is
        (3, 2) or (5, 4) or (6, 4) or (7, 4) or (9, 8) or (10, 8) or (11, 8) or (12, 8) or (13, 8);
}

public sealed record BeatDuration(DurationValue Value, bool Dotted = false, Tuplet? Tuplet = null)
{
    /// <summary>Length in whole notes.</summary>
    public Fraction Length
    {
        get
        {
            var length = new Fraction(1, (int)Value);
            if (Dotted)
            {
                length *= new Fraction(3, 2);
            }

            if (Tuplet is { } t)
            {
                length *= new Fraction(t.Times, t.Enters);
            }

            return length;
        }
    }
}

public readonly record struct TimeSignature(int Numerator, int Denominator)
{
    /// <summary>Length in whole notes.</summary>
    public Fraction Length => new(Numerator, Denominator);
}
