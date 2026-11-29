using TuxGuitar.Gp5.Editing;

namespace TuxGuitar.Mcp;

/// <summary>The one song the server edits. Tool calls run under <see cref="Lock"/>.</summary>
public sealed class SessionState
{
    public SongEditor Editor { get; } = new();

    public object Lock { get; } = new();
}
