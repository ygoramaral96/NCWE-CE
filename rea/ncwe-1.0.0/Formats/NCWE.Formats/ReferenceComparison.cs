namespace NCWE.Formats;

public sealed record ReferenceComparison(string Reference, int Parts, int Vertices, int Triangles, float MaxPositionError, float BoundsError, bool TopologyMatches);
