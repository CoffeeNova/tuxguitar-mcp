namespace TuxGuitar.Gp5.Editing;

public sealed record EditResult(int Added, IReadOnlyList<string> Warnings, IReadOnlyList<int> CreatedMeasures, int? FirstMeasure = null, int? LastMeasure = null);
