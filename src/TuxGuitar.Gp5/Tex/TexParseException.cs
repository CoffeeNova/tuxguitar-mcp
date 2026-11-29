namespace TuxGuitar.Gp5.Tex;

/// <summary>Syntax error in alphaTex text. Line and column are 1-based and point at the offending token.</summary>
public sealed class TexParseException(string message, int line, int column) : Exception(message)
{
    public int Line { get; } = line;

    public int Column { get; } = column;
}
