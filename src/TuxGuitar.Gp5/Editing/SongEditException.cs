namespace TuxGuitar.Gp5.Editing;

/// <summary>A rejected edit. The message is a single line naming the bad value and the allowed range.</summary>
public sealed class SongEditException(string message) : Exception(message);
