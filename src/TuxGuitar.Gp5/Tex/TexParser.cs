namespace TuxGuitar.Gp5.Tex;

/// <summary>Parser for the supported alphaTex subset. Pure syntax, no knowledge of tracks or measures.</summary>
public static class TexParser
{
    /// <exception cref="TexParseException">The text is outside the supported subset.</exception>
    public static IReadOnlyList<TexBar> Parse(string text) => new TexReader(text).ReadAll();
}
