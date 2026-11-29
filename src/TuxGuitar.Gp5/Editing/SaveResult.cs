using TuxGuitar.Gp5.Writing;

namespace TuxGuitar.Gp5.Editing;

public sealed record SaveResult(string Path, IReadOnlyList<PaddedMeasure> Padded);
