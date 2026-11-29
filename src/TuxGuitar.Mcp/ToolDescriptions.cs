namespace TuxGuitar.Mcp;

/// <summary>Tool descriptions are sent to the model with every request, so they stay compact.</summary>
public static class ToolDescriptions
{
    public const string AddTexExample = "\\ts (4 4) 7.2{b (0 4)} -.2{b (4 4)} (5.3 5.4) r |\n:2 3.4{d} :4 -.4";

    public const string AddTex =
        "Append alphaTex bars to a track from start_measure (may equal the measure count to append). Missing bars are created.\n"
        + "Bars split by |. Beat: fret.string (5.2), chord (5.2 7.3), rest r, tie -.S (continues the previous note on string S). "
        + "Sticky duration :1 :2 :4 :8 :16 :32 :64 (default :4), per beat suffix 5.2.8, repeat *N.\n"
        + "Properties go in {} directly after the note or duration, no space. Beat: d dotted, tu 3 tuplet. "
        + "Note: v h pm x g sl lr st tp N nh ah, b (v1 v2 ..) bend in quarter tones spread over the note (full = 4), "
        + "be (pos val ..) pos 0..60 multiple of 5.\n"
        + "At bar start only: \\ts (n d), \\tempo N, \\db. A bar holding only a // comment is empty.\n"
        + "Example:\n"
        + AddTexExample;

    public const string AddBeats =
        "Append beats to one measure of a track. beats is an array of "
        + "{duration: whole|half|quarter|eighth|16th|32nd|64th, dotted?, tuplet?: [3,2], "
        + "notes: [{string (1 = highest), fret (may be omitted when tie), tie?, vibrato?, hammer?, palmMute?, "
        + "tremoloPicking?, deadNote?, ghostNote?, slide?, letRing?, staccato?, harmonic?: natural|artificial, "
        + "bendSemitones?: n, bend?: full|full-release|hold|release|{points: [{position 0..12, value quarter tones}]}}]}. "
        + "notes: [] is a rest. A full bend is value 4. Do not combine bend and bendSemitones.";
}
