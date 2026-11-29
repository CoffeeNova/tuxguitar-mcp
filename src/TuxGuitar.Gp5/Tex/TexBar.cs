using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Tex;

/// <summary>One parsed alphaTex bar. Metadata is null/false when not written in the text.</summary>
public sealed record TexBar(TimeSignature? TimeSignature, int? Tempo, bool DoubleBar, IReadOnlyList<Beat> Beats);
